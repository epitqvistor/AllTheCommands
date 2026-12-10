using System.Collections.Concurrent;
using DualMod.AllTheCommands.Client.Ui;
using LocalExile.Client.Sdk.Engine;
using Xunit;

namespace DualMod.AllTheCommands.Client.Tests;

public class ExternalTabsTests
{
    static (string, Action<IUiControl>, Action, Action<float>, Action) Tab(string title, Action<IUiControl>? build = null) =>
        (title, build ?? (_ => { }), () => { }, _ => { }, () => { });

    static ConcurrentDictionary<string, object> Tabs() =>
        (ConcurrentDictionary<string, object>)ExternalTabs.Registry().GetOrAdd("tabs", _ => new ConcurrentDictionary<string, object>());

    [Fact]
    public void Registry_CreatedOnce_SharedAcrossCalls()
    {
        ConcurrentDictionary<string, object> a = ExternalTabs.Registry();
        Assert.Same(a, ExternalTabs.Registry());
        Assert.Same(a, AppDomain.CurrentDomain.GetData(ExternalTabs.Key));
    }

    [Fact]
    public void PublishHost_ThenWithdraw_KeepsTabs()
    {
        Tabs()["test.keep"] = Tab("Keep");
        try
        {
            string? seen = null;
            ExternalTabs.PublishHost(text => seen = text);
            Assert.True(ExternalTabs.Registry().TryGetValue("host", out object? host));
            ((Action<string>)host!)("hello");
            Assert.Equal("hello", seen);

            ExternalTabs.WithdrawHost();
            Assert.False(ExternalTabs.Registry().ContainsKey("host"));
            Assert.Contains(ExternalTabs.Descriptors(), d => d.Id == "test.keep");
        }
        finally { Tabs().TryRemove("test.keep", out _); }
    }

    [Fact]
    public void PublishPageSize_IsAPlainTupleOtherModsCanRead()
    {
        ExternalTabs.PublishPageSize(2330f, 1224f);
        Assert.Equal((2330f, 1224f), Assert.IsType<ValueTuple<float, float>>(ExternalTabs.Registry()["page"]));
    }

    [Fact]
    public void Descriptors_OrderedByModId()
    {
        Tabs()["test.zz"] = Tab("Z");
        Tabs()["test.aa"] = Tab("A");
        try
        {
            string[] ids = [.. ExternalTabs.Descriptors().Select(d => d.Id).Where(id => id.StartsWith("test.", StringComparison.Ordinal))];
            Assert.Equal(["test.aa", "test.zz"], ids);
        }
        finally
        {
            Tabs().TryRemove("test.zz", out _);
            Tabs().TryRemove("test.aa", out _);
        }
    }

    [Fact]
    public void Registry_IgnoresMalformedDescriptor()
    {
        Tabs()["test.bad"] = "not a tab";
        Tabs()["test.good"] = Tab("Good");
        try
        {
            var ids = ExternalTabs.Descriptors().Select(d => d.Id).ToList();
            Assert.DoesNotContain("test.bad", ids);
            Assert.Contains("test.good", ids);
        }
        finally
        {
            Tabs().TryRemove("test.bad", out _);
            Tabs().TryRemove("test.good", out _);
        }
    }

    [Fact]
    public void ExternalTabPage_SwallowsBuildException()
    {
        var warnings = new List<string>();
        string? shown = null;
        var page = new ExternalTabPage("test.boom", Tab("Boom", _ => throw new InvalidOperationException("kaput")),
            warnings.Add, (_, text) => shown = text);

        page.Build(null!);
        page.OnShown();
        page.OnFrame(0.1f);
        page.Dispose();

        Assert.Equal("Boom", page.Title);
        Assert.Equal("This tab failed: kaput", shown);
        Assert.Contains(warnings, w => w.Contains("test.boom") && w.Contains("kaput"));
    }

    [Fact]
    public void ExternalTabPage_CallsEachDelegate_AndClosedOnce()
    {
        int built = 0, shown = 0, frames = 0, closed = 0;
        var page = new ExternalTabPage("test.ok", ("Ok", _ => built++, () => shown++, _ => frames++, () => closed++),
            _ => { }, (_, _) => { });
        page.Build(null!);
        page.OnShown();
        page.OnFrame(0.1f);
        page.Dispose();
        page.Dispose();
        Assert.Equal((1, 1, 1, 1), (built, shown, frames, closed));
    }

    [Fact]
    public void ExternalTabPage_NeverBuilt_IsNotClosed()
    {
        int closed = 0;
        var page = new ExternalTabPage("test.idle", ("Idle", _ => { }, () => { }, _ => { }, () => closed++),
            _ => { }, (_, _) => { });
        page.Dispose(); // the tab was never selected, so the window never built it
        Assert.Equal(0, closed);
    }
}
