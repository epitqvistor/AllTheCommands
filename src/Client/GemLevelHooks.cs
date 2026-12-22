using System.Runtime.InteropServices;
using DualMod.AllTheCommands.Shared;
using LocalExile.Client.Sdk;
using LocalExile.Client.Sdk.Raw;

namespace DualMod.AllTheCommands.Client;

/// <summary>
/// Makes the client show a gem above its corrupted level (<c>/gem Fireball 40</c>) at its real level. The client keeps the
/// level in the SkillGem component (+0x2c) and never lets it go over the cap + 1, in two places (3.29.3c/d):
/// <list type="bullet">
/// <item>0x1424763d0 works it out from the experience (+0x28) when an item is read. For <see cref="GemExperience"/> it is
/// skipped and the component gets what the reader gives a corrupted level 21 gem (0x142475663): no experience, and the
/// level, here the real one;</item>
/// <item>0x142476520 copies a component and gives any gem over its cap the cap + 1: the source's level goes in again.</item>
/// </list>
/// Every other gem goes through the game's own code. A build whose code differs gets no hook (the bytes are checked), and
/// shows such a gem at its cap.
/// </summary>
public static class GemLevelHooks
{
    private const int DeriveRva = 0x24763D0, CopyRva = 0x2476520;
    private const string DeriveBytes = "48 89 5C 24 18 48 89 74 24 20 57 48 83 EC 50 48 8B F9 33 F6 48 8B 41 20 8B 48 28 39 4F 2C";
    private const string CopyBytes = "40 53 55 56 57 41 56 48 83 EC 60 0F 29 74 24 50 48 8B FA 48 8B F1 45 33 F6 41 8B DE";

    // The component: its gem type's data, the experience and the level.
    private const int TypeOffset = 0x20, ExperienceOffset = 0x28, LevelOffset = 0x2C;
    // The type: its cap, and the highest level its skill has data for (the client's own bound for a level with bonuses, 0x142476adb).
    private const int CapOffset = 0x28, DataLevelOffset = 0x38;

    public static void Install(IClientContext context)
    {
        try
        {
            nint image = context.Addresses.ImageBase;
            // The copy first: with it alone nothing changes, while a level set without it would be lost on the first copy.
            IDisposable copy = context.Raw.InstallHookChain(image + CopyRva, CopyBytes, HookPhase.Post, Copied);
            try { context.Raw.InstallHookChain(image + DeriveRva, DeriveBytes, HookPhase.Pre, Deriving); }
            catch
            {
                copy.Dispose();
                throw;
            }
            // Both are removed by the loader when the mod unloads.
        }
        catch (Exception ex)
        {
            context.Logger.Warn($"Gems above level 21 show as level 20 on this client: {ex.Message}");
        }
    }

    /// <summary>Before the level is worked out; rcx is the component.</summary>
    public static void Deriving(HookContext call)
    {
        nint gem = (nint)call.Args[0];
        if (gem == 0 || GemExperience.LevelOf(Marshal.ReadInt32(gem, ExperienceOffset)) is not { } level) return;
        nint type = Marshal.ReadIntPtr(gem, TypeOffset);
        if (type == 0) return;
        int corrupted = Marshal.ReadInt32(type, CapOffset) + 1;
        Marshal.WriteInt32(gem, ExperienceOffset, 0);
        Marshal.WriteInt32(gem, LevelOffset, Math.Max(corrupted, Math.Min(level, Marshal.ReadInt32(type, DataLevelOffset))));
        call.SkipOriginal = true;
    }

    /// <summary>After a component (rcx) was copied into another (rdx).</summary>
    public static void Copied(HookContext call)
    {
        nint from = (nint)call.Args[0], to = (nint)call.Args[1];
        if (from == 0 || to == 0) return;
        nint type = Marshal.ReadIntPtr(from, TypeOffset);
        if (type == 0 || type != Marshal.ReadIntPtr(to, TypeOffset)) return;
        int level = Marshal.ReadInt32(from, LevelOffset);
        if (level > Marshal.ReadInt32(type, CapOffset) + 1 && level <= GemExperience.MaxLevel) Marshal.WriteInt32(to, LevelOffset, level);
    }
}
