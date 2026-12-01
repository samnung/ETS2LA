using ETS2LA.Overlay.Mac;

namespace ETS2LA.Mac.Tests;

/// <summary>
///  Where the overlay goes on macOS: which window counts as the game's, when the
///  overlay shows, and the coordinate conversions between the system's window
///  list, Cocoa and ImGui.
/// </summary>
public class MacOverlayPlacementTests
{
    static MacWindowInfo W(int number, int pid, bool onScreen, double x, double y, double w, double h, int layer = 0)
        => new(number, pid, layer, onScreen, new MacRect(x, y, w, h));

    [Fact]
    public void The_game_window_is_the_biggest_one_on_screen()
    {
        var windows = new[] { W(1, 7, false, 0, 0, 2056, 39), W(2, 7, true, 628, 224, 800, 552), W(3, 7, true, 0, 0, 2056, 1329, 25) };
        Assert.Equal(new MacRect(0, 0, 2056, 1329), MacOverlayPlacement.GameWindow(windows, new[] { 7 }));
    }

    [Fact]
    public void Windows_that_are_off_screen_do_not_count()
        => Assert.Equal(new MacRect(628, 224, 800, 552), MacOverlayPlacement.GameWindow(
               new[] { W(1, 7, false, 0, 0, 2056, 1329, 25), W(2, 7, true, 628, 224, 800, 552) }, new[] { 7 }));

    [Fact]
    public void Windows_of_other_processes_do_not_count()
        => Assert.Null(MacOverlayPlacement.GameWindow(new[] { W(1, 8, true, 0, 0, 2056, 1329) }, new[] { 7 }));

    [Fact]
    public void A_window_without_a_size_does_not_count()
        => Assert.Null(MacOverlayPlacement.GameWindow(new[] { W(1, 7, true, 0, 0, 0, 0) }, new[] { 7 }));

    [Fact]
    public void No_game_process_means_no_game_window()
        => Assert.Null(MacOverlayPlacement.GameWindow(new[] { W(1, 7, true, 0, 0, 100, 100) }, Array.Empty<int>()));

    [Fact]
    public void The_overlays_own_window_is_never_the_game_window()
        => Assert.Equal(new MacRect(10, 10, 300, 200), MacOverlayPlacement.GameWindow(
               new[] { W(5, 7, true, 0, 0, 2056, 1329, 1000), W(6, 7, true, 10, 10, 300, 200) }, new[] { 7 }, excludeWindowNumber: 5));

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    [InlineData(false, false, false)]
    public void The_overlay_shows_only_with_the_game_in_front_and_on_screen(bool front, bool hasWindow, bool expected)
        => Assert.Equal(expected, MacOverlayPlacement.ShouldShow(front, hasWindow ? new MacRect(0, 0, 10, 10) : null));

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    public void A_hidden_overlay_never_takes_the_mouse(bool interacting, bool shown, bool expected)
        => Assert.Equal(expected, MacOverlayPlacement.AcceptsMouse(interacting, shown));

    [Fact]
    public void Screen_coordinates_are_flipped_for_Cocoa()
        => Assert.Equal(new MacRect(628, 553, 800, 552), MacOverlayPlacement.ToCocoa(new MacRect(628, 224, 800, 552), 1329));

    [Fact]
    public void A_window_on_a_display_above_and_left_of_the_primary_keeps_its_place()
        => Assert.Equal(new MacRect(-1920, 1329, 1920, 1080), MacOverlayPlacement.ToCocoa(new MacRect(-1920, -1080, 1920, 1080), 1329));

    [Fact]
    public void The_screen_is_the_one_holding_the_windows_centre()
    {
        var screens = new[] { new MacRect(0, 0, 2056, 1329), new MacRect(-1920, 1329, 1920, 1080) };
        Assert.Equal(1, MacOverlayPlacement.ScreenFor(new MacRect(-1920, 1329, 1920, 1080), screens));
        Assert.Equal(0, MacOverlayPlacement.ScreenFor(new MacRect(0, 0, 2056, 1329), screens));
        Assert.Equal(0, MacOverlayPlacement.ScreenFor(new MacRect(9000, 9000, 10, 10), screens));
    }

    [Theory]
    [InlineData(0, 1329, 38, 38)]     // full screen under a 38-point notch strip
    [InlineData(0, 1291, 38, 0)]      // ends exactly below the strip
    [InlineData(0, 1310, 38, 19)]     // reaches half way in
    [InlineData(0, 1329, 0, 0)]       // screen without a notch
    public void Top_edge_items_move_down_by_what_the_notch_strip_covers(double y, double height, double safeTop, double expected)
        => Assert.Equal(expected, MacOverlayPlacement.TopInset(new MacRect(0, y, 2056, height), new MacRect(0, 0, 2056, 1329), safeTop));

    [Fact]
    public void The_mouse_is_reported_from_the_windows_top_left()
        => Assert.Equal((100f, 50f), MacOverlayPlacement.MouseInWindow(728, 1055, new MacRect(628, 553, 800, 552)));

    [Fact]
    public void Both_games_are_looked_for_by_process_name()
        => Assert.Equal(new[] { "eurotrucks2", "amtrucks" }, MacOverlayPlacement.GameProcessNames);
}
