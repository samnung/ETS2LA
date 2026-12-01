using ETS2LA.Game.Mac;
using ETS2LA.Notifications;

namespace ETS2LA.Mac.Tests;

/// <summary>
///  When macOS withholds a permission, ETS2LA has to say exactly which one,
///  and where to switch it on.
/// </summary>
public class MacPermissionsTests
{
    [Theory]
    [InlineData(true,  true,  false, new MacPermission[0])]
    [InlineData(true,  false, false, new MacPermission[0])]
    [InlineData(false, true,  false, new[] { MacPermission.Accessibility })]
    [InlineData(false, false, false, new[] { MacPermission.Accessibility })]
    [InlineData(true,  false, true,  new[] { MacPermission.InputMonitoring })]
    [InlineData(false, true,  true,  new[] { MacPermission.Accessibility })]
    [InlineData(false, false, true,  new[] { MacPermission.Accessibility, MacPermission.InputMonitoring })]
    public void Missing_keyboard_permissions(bool accessibility, bool inputMonitoring, bool inputMonitoringRequired, MacPermission[] expected) =>
        Assert.Equal(expected, MacPermissions.MissingForKeyboard(accessibility, inputMonitoring, inputMonitoringRequired));

    [Theory]
    [InlineData(MacPermission.Accessibility,   "Accessibility",    "x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility")]
    [InlineData(MacPermission.InputMonitoring, "Input Monitoring", "x-apple.systempreferences:com.apple.preference.security?Privacy_ListenEvent")]
    [InlineData(MacPermission.AppManagement,   "App Management",   "x-apple.systempreferences:com.apple.preference.security?Privacy_AppBundles")]
    public void Each_permission_has_its_name_and_its_settings_list(MacPermission permission, string name, string url)
    {
        Assert.Equal(name, MacPermissions.DisplayName(permission));
        Assert.Equal(url, MacPermissions.SettingsUrl(permission));
    }

    [Fact]
    public void Nothing_missing_means_no_notice() =>
        Assert.Null(MacPermissions.KeyboardNotice(Array.Empty<MacPermission>()));

    [Fact]
    public void The_notice_names_only_what_is_missing_stays_up_and_has_a_button_per_permission()
    {
        var notice = MacPermissions.KeyboardNotice(new[] { MacPermission.Accessibility })!;

        Assert.Equal("ETS2LA.Mac.KeyboardPermission", notice.Id);
        Assert.Contains("Accessibility", notice.Content);
        Assert.DoesNotContain("Input Monitoring", notice.Content);
        Assert.Contains("restart ETS2LA", notice.Content);
        Assert.Equal(0, notice.CloseAfter);                       // stays until dismissed
        Assert.Equal(NotificationLevel.Warning, notice.Level);
        Assert.Single(notice.Actions);
        Assert.Equal("Open Accessibility settings", notice.Actions[0].Label);
    }

    [Fact]
    public void Both_missing_gives_two_buttons_and_names_both()
    {
        var notice = MacPermissions.KeyboardNotice(new[] { MacPermission.Accessibility, MacPermission.InputMonitoring })!;

        Assert.Contains("Accessibility and Input Monitoring", notice.Content);
        Assert.Equal(
            new[] { "Open Accessibility settings", "Open Input Monitoring settings" },
            notice.Actions.Select(a => a.Label));
    }

    [Theory]
    [InlineData(typeof(UnauthorizedAccessException), "/Games/Euro Truck Simulator 2.app/Contents/MacOS/plugins", true)]
    [InlineData(typeof(UnauthorizedAccessException), "/tmp/plugins", false)]
    [InlineData(typeof(IOException),                 "/Games/Euro Truck Simulator 2.app/Contents/MacOS/plugins", false)]
    public void Only_a_refused_write_inside_an_app_is_an_app_management_denial(Type exception, string path, bool expected) =>
        Assert.Equal(expected, MacPermissions.IsAppManagementDenial((Exception)Activator.CreateInstance(exception)!, path));

    [Fact]
    public void Asking_macOS_about_the_keyboard_permissions_does_not_throw()
    {
        // The answers depend on the machine; this only proves the system calls are reachable.
        MacPermissions.IsAccessibilityGranted();
        MacPermissions.IsInputMonitoringGranted();
    }
}
