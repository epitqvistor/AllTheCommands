using System.Runtime.InteropServices;
using LocalExile.Client.Sdk;
using LocalExile.Client.Sdk.Engine;

namespace DualMod.AllTheCommands.Client.Ui;

/// <summary>
/// Reads and writes a native text box's text around a fault of LECE before 1.8.0 on 3.29.3d: it only touches a text box whose vtable
/// is <c>ui.vtable_textbox</c> (RVA 0x30321A0), but a TextBox loaded from a .ui file is a derived class (vtable 0x20
/// further on), so <see cref="ITextBox.Text"/> reads and writes do nothing and <see cref="ITextBox.TextChanged"/> never
/// fires. Reading takes the content string (offset 0x338) directly, every access checked with VirtualQuery; callers poll
/// it each frame instead of waiting for the event. Writing makes the same game calls LECE would (std::wstring assign
/// with the client's allocator, then the text interface's set-text slot), after checking each address against the
/// address library, so nothing is called on a guess.
/// </summary>
internal static class TextBoxText
{
    private const int ContentOffset = 0x338;
    private const int TextInterfaceOffset = 0x298;
    private const ulong SetTextRva = 0x188F880;   // text interface vtable slot 2: sets the text, frees the passed string
    private const ulong AsTextInputRva = 0x15F2B0; // TextBox (and derived) vtable slot 6: what makes it a text control

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate nint WStringAssign(nint target, [MarshalAs(UnmanagedType.LPWStr)] string text, ulong length);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void SetText(nint textInterface, nint wstring);

    private static IModLogger? _logger;
    private static nint _imageBase;
    private static WStringAssign? _assign;
    private static bool _warned;

    /// <summary>Looks up the game functions the native write needs; without them writes go through LECE alone.</summary>
    public static void Initialize(IClientContext context)
    {
        _logger = context.Logger;
        _imageBase = context.Addresses.ImageBase;
        _assign = context.Addresses.TryResolveAddress("runtime.wstring_assign", out nint assign) && assign != 0
            ? Marshal.GetDelegateForFunctionPointer<WStringAssign>(assign)
            : null;
    }
    // A sanity bound on the length read from game memory, well above any box's MaxLength.
    private const int MaxChars = 4096;

    /// <summary>The box's current text: the content string read directly, or LECE's read when that is not possible.
    /// (LECE's read falls back to the last text written from code, which is stale once the player edits it.)</summary>
    public static string Read(ITextBox box) => ReadContent(box.NativeHandle) ?? box.Text;

    /// <summary>
    /// Sets the text. LECE skips the native write when the text equals what it last recorded, which goes stale as soon as
    /// the player types (it never learns of it), so a different value goes first to force the write through.
    /// </summary>
    public static void Write(ITextBox box, string text)
    {
        if (Read(box) == text) return;
        // LECE's own write first (it works on a plain TextBox), keeping its idea of the text in step.
        box.Text = text.Length == 0 ? " " : string.Empty;
        box.Text = text;
        if (Read(box) == text) return;
        if (NativeWrite(box.NativeHandle, text) is { } failure && !_warned)
        {
            _warned = true;
            _logger?.Warn($"A text box (#{box.NativeHandle:X}) could not be written ({failure}); its text stays as the player left it.");
        }
    }

    /// <summary>Writes the text with the game's own calls; null when done, else why not.</summary>
    private static string? NativeWrite(nint control, string text)
    {
        if (_assign is not { } assign || _imageBase == 0) return "runtime.wstring_assign is not in the address library";
        if (control == 0) return "no native control";
        nint textInterface = control + TextInterfaceOffset;
        if (!Readable(control, TextInterfaceOffset + 8) || !Readable(control + ContentOffset, 0x20)) return "control unreadable";

        // The control must be a text control (its vtable's slot 6 is the game's as-text-input) and the text
        // interface's slot 2 must be the game's set-text function.
        nint vtable = Marshal.ReadIntPtr(control);
        nint interfaceVtable = Marshal.ReadIntPtr(textInterface);
        if (!Readable(vtable, 7 * 8) || !Readable(interfaceVtable, 3 * 8)) return "vtable unreadable";
        nint asTextInput = Marshal.ReadIntPtr(vtable, 6 * 8);
        if (asTextInput != _imageBase + (nint)AsTextInputRva)
            return $"vtable slot 6 is RVA 0x{(long)(asTextInput - _imageBase):X}, not a text control's";
        nint setText = Marshal.ReadIntPtr(interfaceVtable, 2 * 8);
        if (setText != _imageBase + (nint)SetTextRva)
            return $"set-text slot is RVA 0x{(long)(setText - _imageBase):X}";

        // An empty std::wstring (small-buffer, capacity 7) the game fills with its own allocator; set-text takes it over.
        nint wstring = Marshal.AllocHGlobal(0x20);
        try
        {
            for (int i = 0; i < 0x20; i += 8) Marshal.WriteInt64(wstring, i, 0);
            Marshal.WriteInt64(wstring, 0x18, 7);
            assign(wstring, text, (ulong)text.Length);
            Marshal.GetDelegateForFunctionPointer<SetText>(setText)(textInterface, wstring);
        }
        finally
        {
            Marshal.FreeHGlobal(wstring);
        }
        return ReadContent(control) == text ? null : "the text did not change";
    }

    private static string? ReadContent(nint control)
    {
        if (control == 0 || !Readable(control + ContentOffset, 0x20)) return null;
        long size = Marshal.ReadInt64(control, ContentOffset + 0x10);
        long cap = Marshal.ReadInt64(control, ContentOffset + 0x18);
        if (size < 0 || size > MaxChars || cap < 7 || size > cap) return null;
        if (size == 0) return string.Empty;

        nint chars = control + ContentOffset;
        if (cap > 7)
        {
            chars = Marshal.ReadIntPtr(control, ContentOffset);
            if (chars < 0x10000 || chars > 0x7FFF_FFFF_FFFF || (chars & 1) != 0) return null;
        }
        if (!Readable(chars, (int)size * 2)) return null;

        var buffer = new char[size];
        for (int i = 0; i < size; i++)
            buffer[i] = (char)Marshal.ReadInt16(chars, i * 2);
        return new string(buffer);
    }

    internal static bool Readable(nint address, int length)
    {
        nint end = address + length;
        nint cursor = address;
        while (cursor < end)
        {
            if (VirtualQuery(cursor, out MemoryBasicInformation info, (nuint)Marshal.SizeOf<MemoryBasicInformation>()) == 0) return false;
            const uint Commit = 0x1000;
            const uint ReadableMask = 0x02 | 0x04 | 0x08 | 0x20 | 0x40 | 0x80;
            if (info.State != Commit || (info.Protect & ReadableMask) == 0 || (info.Protect & 0x100) != 0) return false;
            cursor = info.BaseAddress + (nint)info.RegionSize;
        }
        return true;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryBasicInformation
    {
        public nint BaseAddress;
        public nint AllocationBase;
        public uint AllocationProtect;
        public ushort PartitionId;
        public nuint RegionSize;
        public uint State;
        public uint Protect;
        public uint Type;
    }

    [DllImport("kernel32.dll")]
    private static extern nuint VirtualQuery(nint address, out MemoryBasicInformation buffer, nuint length);
}
