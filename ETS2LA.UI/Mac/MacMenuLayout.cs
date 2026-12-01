#if MACOS
namespace ETS2LA.UI.Mac;

// This file must not depend on anything outside the base library:
// the Mac tests compile it directly (see Mac/Tests/ETS2LA.Mac.Tests.csproj).

/// <summary> Who receives a menu item's action. </summary>
internal enum MacMenuTarget
{
    /// <summary> Whatever has the focus, a text field for example. </summary>
    FirstResponder,
    /// <summary> The application itself. </summary>
    Application,
    /// <summary> ETS2LA's window, whether or not it has the focus. </summary>
    Window
}

/// <summary>
///  One entry of a menu. <paramref name="Selector"/> is the Objective-C action,
///  <paramref name="Key"/> the letter pressed together with Command.
/// </summary>
internal sealed record MacMenuItem(
    string Title,
    string Selector,
    string Key = "",
    bool Shift = false,
    bool Option = false,
    bool Control = false,
    MacMenuTarget Target = MacMenuTarget.FirstResponder)
{
    public static readonly MacMenuItem Separator = new("", "");
    public bool IsSeparator => Title.Length == 0 && Selector.Length == 0;
}

internal sealed record MacMenu(string Title, IReadOnlyList<MacMenuItem> Items);

/// <summary>
///  The menu bar of the Mac app, as data. <see cref="MacMenuBar"/> turns it into real menus.
/// </summary>
internal static class MacMenuLayout
{
    public static IReadOnlyList<MacMenu> Build(string appName) => new[]
    {
        new MacMenu(appName, new[]
        {
            new MacMenuItem($"About {appName}", "orderFrontStandardAboutPanel:", Target: MacMenuTarget.Application),
            MacMenuItem.Separator,
            new MacMenuItem($"Hide {appName}", "hide:", "h", Target: MacMenuTarget.Application),
            new MacMenuItem("Hide Others", "hideOtherApplications:", "h", Option: true, Target: MacMenuTarget.Application),
            new MacMenuItem("Show All", "unhideAllApplications:", Target: MacMenuTarget.Application),
            MacMenuItem.Separator,
            // Quit closes the window instead of terminating the process: that is the
            // path that asks "Are you sure?" and lets ETS2LA shut down properly.
            new MacMenuItem($"Quit {appName}", "performClose:", "q", Target: MacMenuTarget.Window),
        }),
        new MacMenu("Edit", new[]
        {
            new MacMenuItem("Undo", "undo:", "z"),
            new MacMenuItem("Redo", "redo:", "z", Shift: true),
            MacMenuItem.Separator,
            new MacMenuItem("Cut", "cut:", "x"),
            new MacMenuItem("Copy", "copy:", "c"),
            new MacMenuItem("Paste", "paste:", "v"),
            new MacMenuItem("Select All", "selectAll:", "a"),
        }),
        new MacMenu("Window", new[]
        {
            new MacMenuItem("Minimize", "performMiniaturize:", "m"),
            new MacMenuItem("Zoom", "performZoom:"),
            new MacMenuItem("Close", "performClose:", "w"),
            MacMenuItem.Separator,
            new MacMenuItem("Enter Full Screen", "toggleFullScreen:", "f", Control: true),
        }),
    };
}
#endif
