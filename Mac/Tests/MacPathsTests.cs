using ETS2LA.Game;
using ETS2LA.Game.Mac;

namespace ETS2LA.Mac.Tests;

public class MacPathsTests
{
    static readonly string Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    [Fact]
    public void SteamLibraryVdfPath_is_under_application_support() =>
        Assert.Equal($"{Home}/Library/Application Support/Steam/steamapps/libraryfolders.vdf", MacPaths.SteamLibraryVdfPath());

    [Theory]
    [InlineData(GameType.EuroTruckSimulator2, "/g/Euro Truck Simulator 2.app/Contents/MacOS/eurotrucks2")]
    [InlineData(GameType.AmericanTruckSimulator, "/g/American Truck Simulator.app/Contents/MacOS/amtrucks")]
    public void ExecutablePath_points_inside_the_app_bundle(GameType type, string expected) =>
        Assert.Equal(expected, MacPaths.ExecutablePath("/g", type));

    [Fact]
    public void DocumentsPath_is_under_application_support() =>
        Assert.Equal($"{Home}/Library/Application Support/Euro Truck Simulator 2", MacPaths.DocumentsPath(GameType.EuroTruckSimulator2));

    [Fact]
    public void PluginsPath_is_beside_the_executable() =>
        Assert.Equal("/g/Euro Truck Simulator 2.app/Contents/MacOS/plugins",
            MacPaths.PluginsPath("/g/Euro Truck Simulator 2.app/Contents/MacOS/eurotrucks2"));

    [Fact]
    public void DetectGameType_returns_null_for_a_folder_without_a_game() =>
        Assert.Null(GameHandler.DetectGameType("/nonexistent"));

    [Fact]
    public void DetectGameType_finds_the_installed_ETS2()
    {
        string game = $"{Home}/Library/Application Support/Steam/steamapps/common/Euro Truck Simulator 2";
        if (!Directory.Exists(game)) return; // not installed on this machine
        Assert.Equal(GameType.EuroTruckSimulator2, GameHandler.DetectGameType(game));
    }
}
