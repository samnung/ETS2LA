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

    [Theory]
    [InlineData(false, false, false, "GameNotRunning")]
    [InlineData(false, true, true, "GameNotRunning")]
    [InlineData(true, false, true, "GameNotInFront")]
    [InlineData(true, false, false, "GameNotInFront")]
    [InlineData(true, true, false, "GameHasNoWindow")]
    [InlineData(true, true, true, "Showing")]
    public void Why_the_overlay_is_hidden_is_known(bool running, bool front, bool hasWindow, string expected)
        => Assert.Equal(expected, MacOverlayPlacement.State(running, front, hasWindow ? new MacRect(0, 0, 10, 10) : null).ToString());

    [Fact]
    public void A_full_screen_window_starts_at_the_screens_top_left()
        => Assert.Equal((0f, 0f), MacOverlayPlacement.WindowOffsetInScreen(new MacRect(0, 0, 2056, 1329), new MacRect(0, 0, 2056, 1329)));

    [Fact]
    public void A_smaller_window_is_placed_inside_the_screens_coordinates()
        => Assert.Equal((628f, 224f), MacOverlayPlacement.WindowOffsetInScreen(new MacRect(628, 553, 800, 552), new MacRect(0, 0, 2056, 1329)));

    [Fact]
    public void A_window_on_another_display_is_placed_relative_to_that_display()
        => Assert.Equal((100f, 50f), MacOverlayPlacement.WindowOffsetInScreen(new MacRect(-1820, 1559, 800, 800), new MacRect(-1920, 1329, 1920, 1080)));

    // The interaction control: (interacting, latched) after a key event.
    [Fact]
    public void A_press_toggles_interaction_once_until_the_key_is_released()
    {
        var state = MacOverlayPlacement.NextInteraction(false, false, keyDown: true, isToggle: true, shown: true);
        Assert.Equal((true, true), state);
        state = MacOverlayPlacement.NextInteraction(state.Interacting, state.Latched, keyDown: true, isToggle: true, shown: true);
        Assert.Equal((true, true), state);
        state = MacOverlayPlacement.NextInteraction(state.Interacting, state.Latched, keyDown: false, isToggle: true, shown: true);
        Assert.Equal((true, false), state);
        state = MacOverlayPlacement.NextInteraction(state.Interacting, state.Latched, keyDown: true, isToggle: true, shown: true);
        Assert.Equal((false, true), state);
    }

    [Fact]
    public void Held_interaction_follows_the_key()
    {
        Assert.Equal((true, false), MacOverlayPlacement.NextInteraction(false, false, keyDown: true, isToggle: false, shown: true));
        Assert.Equal((false, false), MacOverlayPlacement.NextInteraction(true, false, keyDown: false, isToggle: false, shown: true));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_key_does_nothing_while_the_overlay_is_hidden(bool isToggle)
    {
        // Right Option is a typing key on many layouts. Typing in another app
        // must not leave the game dimmed and the mouse taken on return.
        Assert.Equal((false, false), MacOverlayPlacement.NextInteraction(false, false, keyDown: true, isToggle, shown: false));
        Assert.Equal((false, false), MacOverlayPlacement.NextInteraction(true, true, keyDown: false, isToggle, shown: false));
    }

    [Fact]
    public void Both_games_are_looked_for_by_process_name()
        => Assert.Equal(new[] { "eurotrucks2", "amtrucks" }, MacOverlayPlacement.GameProcessNames);
}
