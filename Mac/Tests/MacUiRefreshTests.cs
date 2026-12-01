using ETS2LA.UI.Mac;

namespace ETS2LA.Mac.Tests;

/// <summary>
///  Telling the window to redraw from inside a log listener. The logger calls its
///  listeners while holding its lock, and on macOS a redraw request waits for the
///  main thread. The overlay draws on the main thread there, and what it draws may
///  log: with a listener that waits, the two would wait for each other for good.
/// </summary>
public class MacUiRefreshTests
{
    [Fact]
    public void The_caller_is_not_kept_waiting_for_the_refresh()
    {
        using var mayFinish = new ManualResetEventSlim(false);
        using var finished = new ManualResetEventSlim(false);

        var call = Task.Run(() => MacUiRefresh.Later(() =>
        {
            mayFinish.Wait();
            finished.Set();
            return Task.CompletedTask;
        }));

        Assert.True(call.Wait(TimeSpan.FromSeconds(5)), "Later did not return while the refresh was still waiting.");
        Assert.False(finished.IsSet);

        mayFinish.Set();
        Assert.True(finished.Wait(TimeSpan.FromSeconds(5)), "The refresh never ran.");
    }

    [Fact]
    public void A_refresh_that_fails_does_not_bring_anything_down()
    {
        using var ran = new ManualResetEventSlim(false);
        MacUiRefresh.Later(() => { ran.Set(); throw new ObjectDisposedException("page"); });
        Assert.True(ran.Wait(TimeSpan.FromSeconds(5)));
    }
}
