using ETS2LA.Overlay.Mac;

namespace ETS2LA.Mac.Tests;

/// <summary>
///  What the overlay asks macOS: the window list, the front app, the screens.
///  These run against the real system, so they only check what holds on any
///  Mac with someone logged in.
/// </summary>
public class MacSystemTests
{
    [Fact]
    public void The_window_list_has_windows_with_owners()
    {
        var windows = MacSystem.ListWindows();
        Assert.NotEmpty(windows);
        Assert.All(windows, w => Assert.True(w.OwnerPid > 0 && w.WindowNumber > 0));
        Assert.Contains(windows, w => w.OnScreen && w.Bounds.Width > 0 && w.Bounds.Height > 0);
    }

    [Fact]
    public void There_is_a_primary_screen_with_a_size_and_a_scale()
    {
        var screens = MacSystem.Screens();
        Assert.NotEmpty(screens);
        Assert.True(screens[0].Frame.Width > 0 && screens[0].Frame.Height > 0);
        Assert.Equal(0, screens[0].Frame.X);
        Assert.Equal(0, screens[0].Frame.Y);
        Assert.InRange(screens[0].Scale, 1, 3);
        Assert.InRange(screens[0].RefreshRate, 24, 480);
        Assert.InRange(screens[0].SafeAreaTop, 0, 100);
    }

    [Fact]
    public void Some_app_is_in_front() => Assert.True(MacSystem.FrontAppPid() > 0);

    [Fact]
    public void This_process_is_found_by_its_name()
        => Assert.Contains(Environment.ProcessId, MacSystem.PidsOf(new[] { System.Diagnostics.Process.GetCurrentProcess().ProcessName }));

    [Fact]
    public void A_name_nothing_runs_under_gives_no_pids()
        => Assert.Empty(MacSystem.PidsOf(new[] { "no-such-process-ets2la-test" }));

    [Fact]
    public void A_test_thread_is_not_the_main_thread() => Assert.False(MacMainThread.IsMainThread);
}
