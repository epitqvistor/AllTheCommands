using DualMod.AllTheCommands.Shared;
using LocalExile.Client.Sdk;

namespace DualMod.AllTheCommands.Client.Net;

/// <summary>
/// The Foulborn Creator's side of the protocol. Each kind of request keeps only its latest id, so an answer to an older
/// query (the player typed on) is dropped. Answers are raised on the game thread. A build without an answer in
/// <see cref="BuildTimeout"/> seconds is reported as failed so the Generate button never stays locked.
/// </summary>
public sealed class FoulbornClient : IDisposable
{
    public const float BuildTimeout = 15f;

    private readonly IClientContext _context;
    private readonly ReplyGate? _gate;
    private readonly List<IDisposable> _subscriptions = [];
    private int _nextId;
    private int _classesId = -1, _basesId = -1, _uniquesId = -1, _baseDetailId = -1, _uniqueDetailId = -1, _modsId = -1, _lookupId = -1, _modTextId = -1, _crucibleId = -1, _importId = -1, _heldId = -1, _itemTextId = -1;
    private int _previewId = -1, _generateId = -1;
    private float _generateElapsed;

    public FoulbornClient(IClientContext context, ReplyGate? gate = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        _context = context;
        _gate = gate;
        _subscriptions.Add(context.Net.On<FbClassesResponse>(r => Raise(r.RequestId == _classesId, () => ClassesReceived?.Invoke(r))));
        _subscriptions.Add(context.Net.On<FbBasesResponse>(r => Raise(r.RequestId == _basesId, () => BasesReceived?.Invoke(r))));
        _subscriptions.Add(context.Net.On<FbUniquesResponse>(r => Raise(r.RequestId == _uniquesId, () => UniquesReceived?.Invoke(r))));
        _subscriptions.Add(context.Net.On<FbBaseDetailResponse>(r => Raise(r.RequestId == _baseDetailId, () => BaseDetailReceived?.Invoke(r))));
        _subscriptions.Add(context.Net.On<FbUniqueDetailResponse>(r => Raise(r.RequestId == _uniqueDetailId, () => UniqueDetailReceived?.Invoke(r))));
        _subscriptions.Add(context.Net.On<FbModsResponse>(r => Raise(r.RequestId == _modsId, () => ModsReceived?.Invoke(r))));
        _subscriptions.Add(context.Net.On<FbModsResponse>(r => Raise(r.RequestId == _crucibleId, () => CrucibleReceived?.Invoke(r))));
        _subscriptions.Add(context.Net.On<FbModLookupResponse>(r => Raise(r.RequestId == _lookupId, () => ModLookupReceived?.Invoke(r))));
        _subscriptions.Add(context.Net.On<FbModTextResponse>(r => Raise(r.RequestId == _modTextId, () => ModTextReceived?.Invoke(r))));
        // Every Import's answer is raised, a late one (after the tab stopped waiting for it) included, so the codes it
        // could not make are not dropped with it.
        _subscriptions.Add(context.Net.On<FbImportResponse>(r => OnGameThread(() =>
        {
            if (_importIds.Remove(r.RequestId)) ImportCompleted?.Invoke(r, r.RequestId == _importId);
        })));
        _subscriptions.Add(context.Net.On<FbHeldItemResponse>(r => Raise(r.RequestId == _heldId, () => HeldReceived?.Invoke(r))));
        _subscriptions.Add(context.Net.On<FbItemTextResponse>(r => Raise(r.RequestId == _itemTextId, () => ItemTextReceived?.Invoke(r))));
        _subscriptions.Add(context.Net.On<FbBuildResponse>(r => OnGameThread(() => HandleBuild(r))));
    }

    public event Action<FbClassesResponse>? ClassesReceived;
    public event Action<FbBasesResponse>? BasesReceived;
    public event Action<FbUniquesResponse>? UniquesReceived;
    public event Action<FbBaseDetailResponse>? BaseDetailReceived;
    public event Action<FbUniqueDetailResponse>? UniqueDetailReceived;
    public event Action<FbModsResponse>? ModsReceived;
    /// <summary>The Crucible view's list: its own answer, so it and the modifier browser do not drop each other's.</summary>
    public event Action<FbModsResponse>? CrucibleReceived;
    public event Action<FbModLookupResponse>? ModLookupReceived;
    public event Action<FbModTextResponse>? ModTextReceived;
    /// <summary>An Import's answer, and whether it is the answer to the latest Import (false: a late one).</summary>
    public event Action<FbImportResponse, bool>? ImportCompleted;
    public event Action<FbHeldItemResponse>? HeldReceived;
    public event Action<FbItemTextResponse>? ItemTextReceived;
    public event Action<FbBuildResponse>? PreviewReceived;
    public event Action<FbBuildResponse>? GenerateCompleted;

    public bool IsGenerating => _generateId >= 0;

    public void RequestClasses() => _context.Net.Send(new FbClassesRequest(_classesId = ++_nextId));

    public void RequestBases(string query, string classId, int offset, int limit) =>
        _context.Net.Send(new FbBasesRequest(_basesId = ++_nextId, query, classId, offset, limit));

    public void RequestUniques(string query, string classId, bool foulbornOnly, int offset, int limit, bool legacy = false) =>
        _context.Net.Send(new FbUniquesRequest(_uniquesId = ++_nextId, query, classId, foulbornOnly, offset, limit, legacy));

    /// <param name="crucible">The last item's Crucible modifiers: the answer names those that fit this one.</param>
    public void RequestBaseDetail(string baseId, int itemLevel, IReadOnlyList<string>? crucible = null) =>
        _context.Net.Send(new FbBaseDetailRequest(_baseDetailId = ++_nextId, baseId, itemLevel, crucible));

    /// <inheritdoc cref="RequestBaseDetail"/>
    public void RequestUniqueDetail(string name, IReadOnlyList<string>? crucible = null) =>
        _context.Net.Send(new FbUniqueDetailRequest(_uniqueDetailId = ++_nextId, name, crucible));

    /// <summary>Makes every item code into the inventory (server side, one after another).</summary>
    public void RequestImport(IReadOnlyList<string> codes)
    {
        _importIds.Add(_importId = ++_nextId);
        _context.Net.Send(new FbImportRequest(_importId, codes));
    }

    // The Imports sent and not answered yet (on the game thread only).
    private readonly HashSet<int> _importIds = [];

    /// <summary>The item on the cursor as a code.</summary>
    public void RequestHeld() => _context.Net.Send(new FbHeldItemRequest(_heldId = ++_nextId));

    /// <summary>Free mode: the game data's modifiers by id (a pasted item code).</summary>
    public void RequestModLookup(IReadOnlyList<string> ids) =>
        _context.Net.Send(new FbModLookupRequest(_lookupId = ++_nextId, ids));

    /// <summary>Modifiers typed or pasted as the item words them.</summary>
    public void RequestModText(FbModTextRequest request) =>
        _context.Net.Send(request with { RequestId = _modTextId = ++_nextId });

    /// <summary>A copied item, to be read into an item code.</summary>
    public void RequestItemText(string text) =>
        _context.Net.Send(new FbItemTextRequest(_itemTextId = ++_nextId, text));

    /// <summary>Another item took the place of the copied one that is being read: its answer is not wanted any more.</summary>
    public void DropItemText() => _itemTextId = -1;

    public void RequestMods(FbModsRequest request) =>
        _context.Net.Send(request with { RequestId = _modsId = ++_nextId });

    /// <inheritdoc cref="CrucibleReceived"/>
    public void RequestCrucible(FbModsRequest request) =>
        _context.Net.Send(request with { RequestId = _crucibleId = ++_nextId });

    /// <summary>Asks the server to build the item without giving it (the preview); an older preview's answer is dropped.</summary>
    public void RequestPreview(FbSpec spec) => _context.Net.Send(new FbBuildRequest(_previewId = ++_nextId, spec, Deliver: false));

    /// <summary>Builds and gives the item; false (nothing sent) while another one is being made.</summary>
    public bool Generate(FbSpec spec)
    {
        if (IsGenerating) return false;
        _generateId = ++_nextId;
        _generateElapsed = 0f;
        _context.Net.Send(new FbBuildRequest(_generateId, spec, Deliver: true));
        return true;
    }

    /// <summary>Advances the generate timeout (game thread, once per frame).</summary>
    public void OnFrame(float deltaSeconds)
    {
        if (!IsGenerating) return;
        _generateElapsed += deltaSeconds;
        if (_generateElapsed < BuildTimeout) return;
        var timedOut = new FbBuildResponse(_generateId, false, false,
            "No answer from the server. Is the all-the-commands server mod loaded?", [], null);
        _generateId = -1;
        GenerateCompleted?.Invoke(timedOut);
    }

    private void HandleBuild(FbBuildResponse response)
    {
        if (response.RequestId == _generateId)
        {
            _generateId = -1;
            GenerateCompleted?.Invoke(response);
        }
        else if (response.RequestId == _previewId)
        {
            PreviewReceived?.Invoke(response);
        }
    }

    private void Raise(bool current, Action action)
    {
        if (current) OnGameThread(action);
    }

    private void OnGameThread(Action action)
    {
        Action deliver = _gate is { } gate ? () => gate.Run(action) : action;
        if (_context.Scheduler.IsOnGameThread) deliver();
        else _context.Scheduler.RunOnGameThread(deliver);
    }

    public void Dispose()
    {
        foreach (IDisposable subscription in _subscriptions)
            subscription.Dispose();
        _subscriptions.Clear();
        ClassesReceived = null;
        BasesReceived = null;
        UniquesReceived = null;
        BaseDetailReceived = null;
        UniqueDetailReceived = null;
        ModsReceived = null;
        CrucibleReceived = null;
        ModTextReceived = null;
        ItemTextReceived = null;
        PreviewReceived = null;
        GenerateCompleted = null;
    }
}
