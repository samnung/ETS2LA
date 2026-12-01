#if MACOS
using static ETS2LA.Translations.T;

namespace ETS2LA.Networking.Plugins;

/// <summary>
///  Which plugins the macOS build installs.
///
///  Plugin authors list the systems a plugin supports, and most plugins were
///  listed before a macOS build existed. This build is unofficial and runs the
///  same .NET code as Linux, so it also accepts a plugin that supports Linux
///  when macOS is not on its list, and tells the user so. A version that is
///  marked for macOS is always preferred.
///
///  The rule lives here and not in the catalogue classes: those mirror the
///  server's data and are not to be changed.
/// </summary>
public static class MacPluginCompatibility
{
    public static bool IsMarkedForMacOS(NetworkPluginVersion version) =>
        version.SupportedOperatingSystems.Contains(OperatingSystem.MacOS);

    /// <summary> The newest version marked for macOS, otherwise the newest one that supports Linux. </summary>
    public static NetworkPluginVersion? LatestVersionFor(NetworkPlugin plugin, string appVersion) =>
        plugin.GetLatestCompatibleVersion(appVersion, OperatingSystem.MacOS)
        ?? plugin.GetLatestCompatibleVersion(appVersion, OperatingSystem.Linux);

    public static bool IsCompatible(NetworkPlugin plugin, NetworkPluginVersion version, string appVersion) =>
        plugin.IsCompatible(version, appVersion, OperatingSystem.MacOS)
        || plugin.IsCompatible(version, appVersion, OperatingSystem.Linux);

    public static string NotMarkedWarning(string pluginName) =>
        _("{0} is not marked for macOS by its author. It is installed anyway; if it misbehaves, uninstall it.", pluginName);
}
#endif
