using ETS2LA.Networking.Updates;

namespace ETS2LA.Mac.Tests;

/// <summary>
///  The macOS build always gives the updater library a fixed description of
///  itself, so it never goes looking for an installed copy or for packages
///  relative to the working directory (a Finder-launched app runs in "/").
/// </summary>
public class MacUpdateLocatorTests
{
    [Fact]
    public void Locator_reports_the_given_version_and_keeps_packages_in_the_user_data_folder()
    {
        var locator = MacUpdateLocator.Create("2026.12.5315");

        Assert.Equal("ETS2LA", locator.AppId);
        Assert.Equal("2026.12.5315", locator.CurrentlyInstalledVersion!.ToString());
        Assert.True(Path.IsPathRooted(locator.PackagesDir));
        Assert.Equal(
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ETS2LA", "Releases"),
            locator.PackagesDir);
    }

    [Fact]
    public void A_version_that_is_not_a_version_falls_back_instead_of_throwing()
    {
        var locator = MacUpdateLocator.Create("unknown");
        Assert.Equal("0.0.0", locator.CurrentlyInstalledVersion!.ToString());
    }
}
