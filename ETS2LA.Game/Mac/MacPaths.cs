#if MACOS
namespace ETS2LA.Game.Mac;

/// <summary>
///  Every file system location ETS2LA needs on macOS.
///  The games ship as .app bundles there, so most paths differ from Linux.
/// </summary>
public static class MacPaths
{
    private static string ApplicationSupport => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        "Library", "Application Support");

    /// <summary>Location of Steam's libraryfolders.vdf.</summary>
    public static string SteamLibraryVdfPath()
    {
        return Path.Combine(ApplicationSupport, "Steam", "steamapps", "libraryfolders.vdf");
    }

    /// <summary>Name of the game's .app bundle (without extension) and of its documents folder.</summary>
    public static string AppBundleName(GameType type)
    {
        return type == GameType.EuroTruckSimulator2 ? "Euro Truck Simulator 2"
                                                    : "American Truck Simulator";
    }

    /// <summary>The game executable inside the .app bundle in the Steam game folder.</summary>
    public static string ExecutablePath(string gamePath, GameType type)
    {
        return Path.Combine(
            gamePath,
            AppBundleName(type) + ".app",
            "Contents",
            "MacOS",
            type == GameType.EuroTruckSimulator2 ? "eurotrucks2"
                                                 : "amtrucks"
        );
    }

    /// <summary>The folder the game keeps its profiles, mods and game.log.txt in.</summary>
    public static string DocumentsPath(GameType type)
    {
        return Path.Combine(ApplicationSupport, AppBundleName(type));
    }

    /// <summary>The folder the game loads SDK plugins from, next to its executable.</summary>
    public static string PluginsPath(string executablePath)
    {
        return Path.Combine(Path.GetDirectoryName(executablePath) ?? "", "plugins");
    }
}
#endif
