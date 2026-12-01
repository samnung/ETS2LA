#if MACOS
namespace ETS2LA.Overlay.Mac;

/// <summary> A rectangle in points. Which corner the origin is in depends on who gave it. </summary>
internal readonly record struct MacRect(double X, double Y, double Width, double Height);

/// <summary>
///  One entry of the system's window list. Bounds are in CoreGraphics coordinates:
///  the origin is the top-left corner of the primary screen and y grows downwards.
/// </summary>
internal readonly record struct MacWindowInfo(int WindowNumber, int OwnerPid, int Layer, bool OnScreen, MacRect Bounds);

/// <summary> Whether the overlay is on screen, and if not, why not. </summary>
internal enum MacOverlayState
{
    Showing,
    GameNotRunning,
    GameNotInFront,
    GameHasNoWindow,
}

/// <summary>
///  Where the overlay goes on macOS and when it shows. On the other platforms the
///  overlay covers a monitor and is always there; on macOS it covers the game's
///  window and is shown only while the game is the front app, because its window
///  sits above everything else on the screen.
///
///  Nothing here talks to the system, so all of it is covered by tests.
/// </summary>
internal static class MacOverlayPlacement
{
    public static readonly string[] GameProcessNames = { "eurotrucks2", "amtrucks" };

    /// <summary>
    ///  The game's full-screen window sits at level 25 (just above the menu bar).
    ///  A plain floating window (level 3) stays hidden behind it; this was tried.
    /// </summary>
    public const int WindowLevel = 1000;

    /// <summary>
    ///  The game's window: the biggest window with a size that one of the game's
    ///  processes has on screen. The game also owns small windows that are not on
    ///  screen, and shows a small launch window before it goes full screen.
    /// </summary>
    public static MacRect? GameWindow(IEnumerable<MacWindowInfo> windows, IReadOnlyCollection<int> gamePids, int excludeWindowNumber = 0)
    {
        MacRect? best = null;
        foreach (var window in windows)
        {
            if (!window.OnScreen || !gamePids.Contains(window.OwnerPid)) continue;
            if (excludeWindowNumber != 0 && window.WindowNumber == excludeWindowNumber) continue;
            if (window.Bounds.Width <= 0 || window.Bounds.Height <= 0) continue;
            if (best == null || Area(window.Bounds) > Area(best.Value))
                best = window.Bounds;
        }
        return best;
    }

    private static double Area(MacRect rect) => rect.Width * rect.Height;

    public static bool ShouldShow(bool gameIsFrontApp, MacRect? gameWindow) => gameIsFrontApp && gameWindow != null;

    /// <summary> The same decision as ShouldShow, with the reason when the answer is no. </summary>
    public static MacOverlayState State(bool gameRunning, bool gameIsFrontApp, MacRect? gameWindow)
    {
        if (!gameRunning) return MacOverlayState.GameNotRunning;
        if (!gameIsFrontApp) return MacOverlayState.GameNotInFront;
        if (gameWindow == null) return MacOverlayState.GameHasNoWindow;
        return MacOverlayState.Showing;
    }

    /// <summary>
    ///  The interaction control after a key event: whether the overlay takes the
    ///  mouse, and (for the toggle setting) whether this press has been counted
    ///  already. While the overlay is hidden the key does nothing and interaction
    ///  is off: the key is a typing key on many keyboard layouts, and typing in
    ///  another app must not leave the game dimmed with its mouse taken.
    /// </summary>
    public static (bool Interacting, bool Latched) NextInteraction(bool interacting, bool latched, bool keyDown, bool isToggle, bool shown)
    {
        if (!shown)
            return (false, false);

        if (!isToggle)
            return (keyDown, false);

        if (keyDown && !latched)
            return (!interacting, true);
        if (!keyDown && latched)
            return (interacting, false);
        return (interacting, latched);
    }

    /// <summary> A hidden overlay must never take clicks meant for whatever is on screen instead. </summary>
    public static bool AcceptsMouse(bool interacting, bool shown) => interacting && shown;

    /// <summary>
    ///  From the window list's coordinates to Cocoa's: origin at the bottom-left
    ///  corner of the primary screen, y growing upwards.
    /// </summary>
    public static MacRect ToCocoa(MacRect cg, double primaryScreenHeight)
        => new(cg.X, primaryScreenHeight - cg.Y - cg.Height, cg.Width, cg.Height);

    /// <summary> Index of the screen holding the window's centre; the first screen when none does. </summary>
    public static int ScreenFor(MacRect windowCocoa, IReadOnlyList<MacRect> screenFramesCocoa)
    {
        double centreX = windowCocoa.X + windowCocoa.Width / 2;
        double centreY = windowCocoa.Y + windowCocoa.Height / 2;
        for (int i = 0; i < screenFramesCocoa.Count; i++)
        {
            var screen = screenFramesCocoa[i];
            if (centreX >= screen.X && centreX < screen.X + screen.Width &&
                centreY >= screen.Y && centreY < screen.Y + screen.Height)
                return i;
        }
        return 0;
    }

    /// <summary>
    ///  How far the window reaches into the strip at the top of the screen that the
    ///  notch cuts into. Things the overlay pins to its top edge are moved down by this.
    /// </summary>
    public static double TopInset(MacRect windowCocoa, MacRect screenCocoa, double safeAreaTop)
    {
        double stripBottom = screenCocoa.Y + screenCocoa.Height - safeAreaTop;
        double windowTop = windowCocoa.Y + windowCocoa.Height;
        return Math.Clamp(windowTop - stripBottom, 0, Math.Max(0, safeAreaTop));
    }

    /// <summary>
    ///  Where the window's top-left corner is inside its screen, counted from the
    ///  screen's top-left corner with y growing downwards. Panels are positioned
    ///  in the screen's coordinates, so that a window that changes size (the game
    ///  shows a small launch window before it goes full screen) does not push
    ///  them around; the window shows the part of the screen it covers.
    /// </summary>
    public static (float X, float Y) WindowOffsetInScreen(MacRect windowCocoa, MacRect screenCocoa)
        => MouseInWindow(windowCocoa.X, windowCocoa.Y + windowCocoa.Height, screenCocoa);

    /// <summary>
    ///  The mouse as ImGui wants it: from the window's top-left corner, y growing
    ///  downwards. The system reports it in Cocoa's screen coordinates.
    /// </summary>
    public static (float X, float Y) MouseInWindow(double mouseX, double mouseY, MacRect windowCocoa)
        => ((float)(mouseX - windowCocoa.X), (float)(windowCocoa.Y + windowCocoa.Height - mouseY));
}
#endif
