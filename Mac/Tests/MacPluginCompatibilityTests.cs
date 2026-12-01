using ETS2LA.Networking.Plugins;
using PluginSystem = ETS2LA.Networking.Plugins.OperatingSystem;

namespace ETS2LA.Mac.Tests;

/// <summary>
///  Plugin authors list the systems a plugin supports. Most plugins were listed
///  before a macOS build existed. The Mac build accepts a plugin that supports
///  Linux even when macOS is not on its list (the owner's decision), but it
///  prefers a version that is marked for macOS.
/// </summary>
public class MacPluginCompatibilityTests
{
    private const string AppVersion = "2026.12.5315";

    private static NetworkPluginVersion Version(string version, params PluginSystem[] systems) => new()
    {
        Version = version,
        AppVersion = new PluginVersionSupport { LowerBound = ">=2026.9.5026" },
        SupportedOperatingSystems = systems.ToList(),
        SupportedRegions = new List<Region> { Region.Global }
    };

    private static NetworkPlugin Plugin(params NetworkPluginVersion[] versions) => new()
    {
        Id = "someone.someplugin",
        Versions = versions.ToList()
    };

    [Fact]
    public void A_plugin_listed_for_linux_but_not_macos_can_be_installed_on_the_mac_build()
    {
        var plugin = Plugin(Version("1.0.0", PluginSystem.Windows, PluginSystem.Linux));

        Assert.Equal("1.0.0", MacPluginCompatibility.LatestVersionFor(plugin, AppVersion)?.Version);
        Assert.True(MacPluginCompatibility.IsCompatible(plugin, plugin.Versions[0], AppVersion));
    }

    [Fact]
    public void A_plugin_listed_for_windows_only_cannot()
    {
        var plugin = Plugin(Version("1.0.0", PluginSystem.Windows));

        Assert.Null(MacPluginCompatibility.LatestVersionFor(plugin, AppVersion));
        Assert.False(MacPluginCompatibility.IsCompatible(plugin, plugin.Versions[0], AppVersion));
    }

    [Fact]
    public void A_version_marked_for_macos_is_preferred_over_a_newer_one_that_is_not()
    {
        var plugin = Plugin(
            Version("1.0.0", PluginSystem.Windows, PluginSystem.Linux, PluginSystem.MacOS),
            Version("2.0.0", PluginSystem.Windows, PluginSystem.Linux));

        Assert.Equal("1.0.0", MacPluginCompatibility.LatestVersionFor(plugin, AppVersion)?.Version);
    }

    [Fact]
    public void The_app_version_a_plugin_needs_still_applies()
    {
        var plugin = Plugin(Version("1.0.0", PluginSystem.Windows, PluginSystem.Linux));

        Assert.Null(MacPluginCompatibility.LatestVersionFor(plugin, "2026.8.1"));
        Assert.False(MacPluginCompatibility.IsCompatible(plugin, plugin.Versions[0], "2026.8.1"));
    }

    [Fact]
    public void The_catalogue_classes_themselves_still_match_strictly()
    {
        // The rule lives beside them, not in them: they mirror the server's data and are not ours to change.
        var noMac = Plugin(Version("1.0.0", PluginSystem.Windows, PluginSystem.Linux));

        Assert.Null(noMac.GetLatestCompatibleVersion(AppVersion, PluginSystem.MacOS));
        Assert.Equal("1.0.0", noMac.GetLatestCompatibleVersion(AppVersion, PluginSystem.Linux)?.Version);
    }

    [Fact]
    public void A_version_is_known_to_be_marked_for_macos_or_not()
    {
        Assert.True(MacPluginCompatibility.IsMarkedForMacOS(Version("1.0.0", PluginSystem.Linux, PluginSystem.MacOS)));
        Assert.False(MacPluginCompatibility.IsMarkedForMacOS(Version("1.0.0", PluginSystem.Windows, PluginSystem.Linux)));
    }

    [Fact]
    public void The_warning_names_the_plugin_and_says_how_to_back_out()
    {
        string warning = MacPluginCompatibility.NotMarkedWarning("Visualization Sockets");

        Assert.Contains("Visualization Sockets", warning);
        Assert.Contains("macOS", warning);
        Assert.Contains("uninstall", warning);
    }
}
