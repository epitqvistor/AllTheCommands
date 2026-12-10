using System.Collections.Concurrent;
using LocalExile.Client.Sdk.Engine;

namespace DualMod.AllTheCommands.Client.Ui;

/// <summary>
/// Tabs from other client mods, contract <c>AllTheCommands.ExternalTabs.v1</c>. Every client mod loads in its own
/// AssemblyLoadContext and shares only the BCL and LocalExile.Client.Sdk, so the contract uses only those types:
/// <list type="bullet">
///   <item><c>AppDomain.CurrentDomain.GetData("AllTheCommands.ExternalTabs.v1")</c> is a
///   <c>ConcurrentDictionary&lt;string, object&gt;</c>, created under <c>lock (AppDomain.CurrentDomain)</c> by whoever
///   comes first and never removed.</item>
///   <item>Its entry <c>"host"</c> is an <c>Action&lt;string&gt;</c> that shows a line in the window's footer, present
///   while All The Commands is loaded.</item>
///   <item>Its entry <c>"page"</c> is a <c>(float Width, float Height)</c>: the room a tab's layout has in the window, in
///   .ui units, set before any tab is built (All The Commands 2.0.0 and later).</item>
///   <item>Its entry <c>"tabs"</c> is a <c>ConcurrentDictionary&lt;string, object&gt;</c>: mod id →
///   <c>(string Title, Action&lt;IUiControl&gt; Build, Action Shown, Action&lt;float&gt; Frame, Action Closed)</c>.
///   A mod adds its tab on load and removes it on unload. The window reads the list each time it opens, after its own
///   tabs, ordered by mod id.</item>
/// </list>
/// </summary>
public static class ExternalTabs
{
    public const string Key = "AllTheCommands.ExternalTabs.v1";
    public const string HostEntry = "host";
    public const string TabsEntry = "tabs";
    public const string PageEntry = "page";

    public sealed record Descriptor(string Id, (string Title, Action<IUiControl> Build, Action Shown, Action<float> Frame, Action Closed) Tab);

    public static ConcurrentDictionary<string, object> Registry()
    {
        lock (AppDomain.CurrentDomain)
        {
            if (AppDomain.CurrentDomain.GetData(Key) is ConcurrentDictionary<string, object> existing)
                return existing;
            var created = new ConcurrentDictionary<string, object>(StringComparer.Ordinal);
            AppDomain.CurrentDomain.SetData(Key, created);
            return created;
        }
    }

    public static void PublishHost(Action<string> status)
    {
        ArgumentNullException.ThrowIfNull(status);
        Registry()[HostEntry] = status;
    }

    public static void PublishPageSize(float width, float height) => Registry()[PageEntry] = (width, height);

    public static void WithdrawHost() => Registry().TryRemove(HostEntry, out _);

    /// <summary>The registered tabs, ordered by mod id; an entry of any other shape is skipped.</summary>
    public static IReadOnlyList<Descriptor> Descriptors()
    {
        if (!Registry().TryGetValue(TabsEntry, out object? raw) || raw is not ConcurrentDictionary<string, object> tabs)
            return [];
        var list = new List<Descriptor>();
        foreach (KeyValuePair<string, object> entry in tabs)
            if (entry.Value is ValueTuple<string, Action<IUiControl>, Action, Action<float>, Action> tab
                && !string.IsNullOrWhiteSpace(tab.Item1) && tab.Item2 is not null)
                list.Add(new Descriptor(entry.Key, tab));
        list.Sort((a, b) => StringComparer.Ordinal.Compare(a.Id, b.Id));
        return list;
    }

    /// <summary>One page factory per registered tab, for <see cref="MainWindow"/>.</summary>
    public static IEnumerable<Func<MainWindow, ITabPage>> Factories() =>
        Descriptors().Select(d => (Func<MainWindow, ITabPage>)(main => new ExternalTabPage(d.Id, d.Tab,
            main.Context.Logger.Warn,
            (parent, text) =>
            {
                ILabel label = main.Context.Game.Ui.CreateLabel(parent, text, $"atc_ext_error_{d.Id}");
                label.SetPosition(12f, 12f);
                label.ForegroundColor = Theme.Error;
            })));
}
