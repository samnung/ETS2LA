using ETS2LA.Logging;
using ETS2LA.Networking.Updates;

namespace ETS2LA.Mac.Tests;

/// <summary>
///  The macOS build is a local fork that is updated with git. It must never
///  offer or apply ETS2LA's own (Windows / Linux) updates.
/// </summary>
public class MacUpdaterTests
{
    static MacUpdaterTests()
    {
        // The updater needs Velopack to be set up, which the app does first thing in Main.
        // Same test locator as the app's debug builds use.
        Velopack.VelopackApp.Build()
            .SetLocator(new Velopack.Locators.TestVelopackLocator(
                appId: "ETS2LA",
                version: "2026.8.1",
                packagesDir: Path.Combine(Path.GetTempPath(), "ETS2LA", "TestPackages")))
            .Run();
    }

    [Fact]
    public void Channel_name_is_a_mac_channel_that_upstream_does_not_publish()
    {
        Assert.StartsWith("osx-", Updater.Current.GetSelectedChannelName());
    }

    [Fact]
    public void CheckForUpdates_finds_nothing_and_says_updates_are_disabled()
    {
        var logged = new List<string>();
        Logger.OnLog += entry => { lock (logged) logged.Add(entry.Item2); };

        var update = Updater.Current.CheckForUpdates();

        Assert.Null(update);
        lock (logged)
            Assert.Contains(logged, line => line.Contains("Updates are disabled on the macOS build"));
    }
}
