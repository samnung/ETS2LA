#if MACOS
using System.Diagnostics;
using System.Runtime.InteropServices;
using ETS2LA.Notifications;
using static ETS2LA.Translations.T;

namespace ETS2LA.Game.Mac;

/// <summary> The macOS privacy permissions ETS2LA can run into. </summary>
public enum MacPermission
{
    /// <summary> Needed to see key presses while another app (the game) has the focus. </summary>
    Accessibility,
    InputMonitoring,
    /// <summary> Needed to put the plugins into the game's app bundle. </summary>
    AppManagement
}

/// <summary>
///  macOS withholds some abilities until the user allows them in System Settings.
///  This works out which permission is missing, and tells the user where to switch
///  it on. ETS2LA never changes these settings itself, it only opens the right list.
/// </summary>
public static class MacPermissions
{
    /// <summary>
    ///  Whether key bindings need Input Monitoring on top of Accessibility.
    ///  Seen so far: Input Monitoring without Accessibility is not enough.
    ///  Whether Accessibility alone is enough is checked at acceptance; flip this if it is not.
    /// </summary>
    public const bool InputMonitoringRequired = false;

    [DllImport("/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices")]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool AXIsProcessTrusted();

    [DllImport("/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics")]
    [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool CGPreflightListenEventAccess();

    public static bool IsAccessibilityGranted() => AXIsProcessTrusted();

    public static bool IsInputMonitoringGranted() => CGPreflightListenEventAccess();

    /// <summary> The permissions that still have to be granted before key bindings work. </summary>
    public static IReadOnlyList<MacPermission> MissingForKeyboard(
        bool accessibilityGranted, bool inputMonitoringGranted, bool inputMonitoringRequired)
    {
        var missing = new List<MacPermission>();
        if (!accessibilityGranted)
            missing.Add(MacPermission.Accessibility);
        if (inputMonitoringRequired && !inputMonitoringGranted)
            missing.Add(MacPermission.InputMonitoring);
        return missing;
    }

    /// <summary> The name of the list in System Settings, Privacy &amp; Security. </summary>
    public static string DisplayName(MacPermission permission) => permission switch
    {
        MacPermission.Accessibility => "Accessibility",
        MacPermission.InputMonitoring => "Input Monitoring",
        MacPermission.AppManagement => "App Management",
        _ => permission.ToString()
    };

    /// <summary> The link that opens this permission's list in System Settings. </summary>
    public static string SettingsUrl(MacPermission permission)
    {
        string pane = permission switch
        {
            MacPermission.Accessibility => "Privacy_Accessibility",
            MacPermission.InputMonitoring => "Privacy_ListenEvent",
            MacPermission.AppManagement => "Privacy_AppBundles",
            _ => "Privacy"
        };
        return "x-apple.systempreferences:com.apple.preference.security?" + pane;
    }

    public static void OpenSettings(MacPermission permission)
    {
        try { Process.Start("/usr/bin/open", SettingsUrl(permission))?.Dispose(); }
        catch { /* Nothing useful to do: the notice still says where to go. */ }
    }

    private static NotificationAction OpenSettingsAction(MacPermission permission, bool primary) => new()
    {
        Label = _("Open {0} settings", DisplayName(permission)),
        IsPrimary = primary,
        Action = () => OpenSettings(permission)
    };

    /// <summary>
    ///  The notice shown in the app window when key bindings cannot work.
    ///  Null when nothing is missing.
    /// </summary>
    public static Notification? KeyboardNotice(IReadOnlyList<MacPermission> missing)
    {
        if (missing.Count == 0)
            return null;

        string names = string.Join(" " + _("and") + " ", missing.Select(DisplayName));
        return new Notification
        {
            Id = "ETS2LA.Mac.KeyboardPermission",
            Title = _("Keyboard bindings are off"),
            Content = _("ETS2LA needs the {0} permission to see key presses. Switch on ETS2LA in that list, then restart ETS2LA.", names),
            Level = NotificationLevel.Warning,
            IsProgressIndeterminate = false,
            CloseAfter = 0,
            Actions = missing.Select((permission, index) => OpenSettingsAction(permission, index == 0)).ToList()
        };
    }

    /// <summary>
    ///  True when a failed write looks like macOS refusing to let ETS2LA change another
    ///  app's bundle. That refusal arrives as a plain "access denied".
    /// </summary>
    public static bool IsAppManagementDenial(Exception exception, string destinationPath) =>
        exception is UnauthorizedAccessException &&
        destinationPath.Contains(".app/", StringComparison.OrdinalIgnoreCase);

    /// <summary> The notice shown when the game's plugins could not be installed or removed for that reason. </summary>
    public static Notification AppManagementNotice(string id, string title, string gameName) => new()
    {
        Id = id,
        Title = title,
        Content = AppManagementMessage(gameName),
        Level = NotificationLevel.Danger,
        IsProgressIndeterminate = false,
        CloseAfter = 0,
        Actions = new List<NotificationAction> { OpenSettingsAction(MacPermission.AppManagement, primary: true) }
    };

    public static string AppManagementMessage(string gameName) =>
        _("macOS did not let ETS2LA change {0}'s files. Allow ETS2LA under Privacy & Security → App Management, then try again.", gameName);
}
#endif
