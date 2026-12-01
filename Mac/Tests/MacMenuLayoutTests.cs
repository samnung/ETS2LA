using ETS2LA.UI.Mac;

namespace ETS2LA.Mac.Tests;

/// <summary>
///  The Mac app's menu bar: the standard application, Edit and Window menus
///  with the shortcuts every Mac app has.
/// </summary>
public class MacMenuLayoutTests
{
    static MacMenuItem Item(string menu, string title) =>
        MacMenuLayout.Build("ETS2LA").Single(m => m.Title == menu).Items.Single(i => i.Title == title);

    [Fact]
    public void There_are_exactly_the_app_edit_and_window_menus() =>
        Assert.Equal(new[] { "ETS2LA", "Edit", "Window" }, MacMenuLayout.Build("ETS2LA").Select(m => m.Title));

    [Theory]
    [InlineData("ETS2LA", "About ETS2LA", "orderFrontStandardAboutPanel:", "")]
    [InlineData("ETS2LA", "Hide ETS2LA", "hide:", "h")]
    [InlineData("ETS2LA", "Show All", "unhideAllApplications:", "")]
    [InlineData("Edit", "Undo", "undo:", "z")]
    [InlineData("Edit", "Cut", "cut:", "x")]
    [InlineData("Edit", "Copy", "copy:", "c")]
    [InlineData("Edit", "Paste", "paste:", "v")]
    [InlineData("Edit", "Select All", "selectAll:", "a")]
    [InlineData("Window", "Minimize", "performMiniaturize:", "m")]
    [InlineData("Window", "Zoom", "performZoom:", "")]
    [InlineData("Window", "Close", "performClose:", "w")]
    public void Item_has_its_selector_and_shortcut(string menu, string title, string selector, string key)
    {
        var item = Item(menu, title);
        Assert.Equal(selector, item.Selector);
        Assert.Equal(key, item.Key);
    }

    [Fact]
    public void Redo_is_shift_z()
    {
        var item = Item("Edit", "Redo");
        Assert.Equal(("redo:", "z", true), (item.Selector, item.Key, item.Shift));
    }

    [Fact]
    public void Hide_others_is_option_h()
    {
        var item = Item("ETS2LA", "Hide Others");
        Assert.Equal(("hideOtherApplications:", "h", true), (item.Selector, item.Key, item.Option));
    }

    [Fact]
    public void Full_screen_is_control_f()
    {
        var item = Item("Window", "Enter Full Screen");
        Assert.Equal(("toggleFullScreen:", "f", true), (item.Selector, item.Key, item.Control));
    }

    [Fact]
    public void Quit_closes_the_window_so_it_asks_first_and_shuts_down_cleanly()
    {
        // terminate: would end the process from inside the window library, without
        // the "Are you sure?" question and without ETS2LA's own shutdown.
        var quit = Item("ETS2LA", "Quit ETS2LA");
        Assert.Equal(("performClose:", "q", MacMenuTarget.Window), (quit.Selector, quit.Key, quit.Target));
    }

    [Fact]
    public void The_app_menu_uses_the_given_name()
    {
        var titles = MacMenuLayout.Build("Other").First().Items.Select(i => i.Title).ToList();
        Assert.Contains("About Other", titles);
        Assert.Contains("Quit Other", titles);
    }
}
