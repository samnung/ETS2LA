#if MACOS
using NuGet.Versioning;
using Velopack.Locators;

namespace ETS2LA.Networking.Updates;

/// <summary>
///  The macOS build is a local build that is updated with git, never by the
///  updater. The updater library still wants to know what it is running in,
///  so it always gets this fixed description: nothing is looked up on disk,
///  and nothing depends on the working directory (a Finder-launched app runs in "/").
/// </summary>
public static class MacUpdateLocator
{
    public static IVelopackLocator Create(string version)
    {
        if (!SemanticVersion.TryParse(version, out _))
            version = "0.0.0";

        string packages = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ETS2LA", "Releases");

        return new TestVelopackLocator(appId: "ETS2LA", version: version, packagesDir: packages);
    }
}
#endif
