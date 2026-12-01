using ETS2LA.Game;
using ETS2LA.Game.Mac;
using ETS2LA.Notifications;

namespace ETS2LA.Mac.Tests;

/// <summary>
///  Installs the game plugins into a made-up game folder, laid out like the
///  real one on macOS, so the real game is never touched.
/// </summary>
public class MacSdkInstallTests : IDisposable
{
    private const string Version = "1.62";

    private readonly string _gamePath;
    private readonly Installation _installation;
    private readonly string _plugins;

    public MacSdkInstallTests()
    {
        _gamePath = Path.Combine(Path.GetTempPath(), "ETS2LA-test-game-" + Guid.NewGuid().ToString("N")[..8]);
        string executable = MacPaths.ExecutablePath(_gamePath, GameType.EuroTruckSimulator2);
        Directory.CreateDirectory(Path.GetDirectoryName(executable)!);
        File.WriteAllText(executable, "");

        _installation = new Installation
        {
            Type = GameType.EuroTruckSimulator2,
            Path = _gamePath,
            DocumentsPath = Path.Combine(_gamePath, "documents"),
            ExecutablePath = executable,
            Version = Version
        };
        _plugins = Path.Combine(_gamePath, "Euro Truck Simulator 2.app", "Contents", "MacOS", "plugins");
    }

    public void Dispose()
    {
        try { Directory.Delete(_gamePath, recursive: true); } catch { }
    }

    [Fact]
    public void Sdk_is_not_installed_in_a_fresh_game_folder()
    {
        Assert.False(_installation.IsSDKInstalled(Version));
    }

    [Fact]
    public void InstallSDK_puts_both_plugins_and_the_marker_beside_the_executable()
    {
        Assert.True(_installation.InstallSDK(Version));

        Assert.True(File.Exists(Path.Combine(_plugins, "libscs-telemetry.dylib")));
        Assert.True(File.Exists(Path.Combine(_plugins, "libscs_sdk_controller.dylib")));
        Assert.True(File.Exists(Path.Combine(_plugins, "ets2la_" + Version)));
        Assert.True(_installation.IsSDKInstalled(Version));
    }

    [Fact]
    public void UninstallSDK_removes_what_was_installed()
    {
        _installation.InstallSDK(Version);

        Assert.True(_installation.UninstallSDK(Version));

        Assert.False(File.Exists(Path.Combine(_plugins, "libscs-telemetry.dylib")));
        Assert.False(File.Exists(Path.Combine(_plugins, "libscs_sdk_controller.dylib")));
        Assert.False(_installation.IsSDKInstalled(Version));
    }

    [Fact]
    public void A_refused_install_says_to_allow_ETS2LA_under_App_Management()
    {
        // A read-only executable folder gives the same exception type as macOS's App Management refusal.
        string executableFolder = Path.GetDirectoryName(_plugins)!;
        File.SetUnixFileMode(executableFolder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            Assert.False(_installation.InstallSDK(Version));

            var notice = NotificationHandler.Current.GetActiveNotifications().Single(n => n.Id == "ETS2LA.Game.SDK.Install.Error");
            Assert.Contains("App Management", notice.Content);
            Assert.Equal("Open App Management settings", notice.Actions.Single().Label);
        }
        finally
        {
            File.SetUnixFileMode(executableFolder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }
}
