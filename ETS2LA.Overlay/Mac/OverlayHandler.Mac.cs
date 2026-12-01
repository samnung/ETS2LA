#if MACOS
using System.Diagnostics;
using System.Numerics;

using Hexa.NET.ImGui;
using Hexa.NET.ImGui.Backends.OpenGL3;
using Hexa.NET.OpenGL;

using ETS2LA.Game.Telemetry;
using ETS2LA.Logging;
using ETS2LA.Overlay.AR;
using ETS2LA.Overlay.Mac;
using static ETS2LA.Translations.T;

namespace ETS2LA.Overlay;

/// <summary>
///  The overlay's render loop on macOS.
///
///  What differs from the other platforms:
///   - no GLFW: the window and OpenGL context are the overlay's own
///     (MacOverlayWindow), and ImGui is told the display size and the mouse
///     here instead of by ImGui's GLFW backend;
///   - the render thread is only the clock: each frame is drawn on the main
///     thread, the only one macOS lets handle windows, so panel and
///     road-drawing callbacks of plugins run on the main thread here;
///   - the overlay covers the game's window instead of a monitor, and is shown
///     only while the game is the front app.
/// </summary>
public partial class OverlayHandler
{
    private MacOverlayWindow? macWindow;

    // Panels are positioned in the coordinates of the screen the game is on, in
    // points from its top-left corner, like on the other platforms where the
    // overlay covers a monitor. These are that screen's size, read by
    // OverlayWidth and OverlayHeight, and what goes with it.
    private float macWidth;
    private float macHeight;
    private float macRefreshRate = 60;
    private MacRect macScreenFrame;
    // The overlay's window covers the game's window, which is all of that screen
    // in full screen and a part of it otherwise (the game's launch window, or
    // the game in a window). This is the part, in the same coordinates.
    private float macViewX;
    private float macViewY;
    private float macViewWidth;
    private float macViewHeight;
    // How far things pinned to the top edge are moved down to clear the notch.
    private float macTopInset;
    // Pixels per point of the display the overlay is on.
    private float macScale = 1;
    // Read by the interaction control, which is called from the input thread.
    private volatile bool macShown;
    // Kept for as long as the app runs: ImGui holds on to the pointer.
    private IntPtr macIniPath;

    private readonly Stopwatch macClock = Stopwatch.StartNew();
    private double macLastFrameAt;

    private void RunMac()
    {
        // The Display settings page reads these.
        Monitors = new();
        MonitorModes = new();

        if (overlaySettings.DisableOverlay)
        {
            Logger.Error(_("Overlay is disabled in settings, skipping initialization."));
            AR = new ARRenderer(null); // null renderer, won't actually do anything
            return;
        }

        try
        {
            MacMainThread.Run(() =>
            {
                macWindow = MacOverlayWindow.Create();
                gl = new GL(new MacGLContext(macWindow));
                if (!InitImGui())
                    throw new InvalidOperationException("ImGui could not be set up.");

                MacUseSettingsFolder();

                // One whole frame into the window while it is still hidden: if
                // ImGui, the renderer or the context cannot work, this is where
                // it shows, before anything is put over the game. It also creates
                // the road-drawing renderer, which plugins register with as soon
                // as they are enabled, long before the game may be in front.
                //
                // Panels take their starting positions from the overlay's size the
                // first time they are drawn, so this frame already uses a screen's
                // size, not some small placeholder.
                List<MacScreen> screens = MacSystem.Screens();
                if (screens.Count == 0)
                    throw new InvalidOperationException("macOS reports no display.");
                macWindow.SetFrame(screens[0].Frame);
                MacUseScreen(screens[0], screens[0].Frame);
                MacDrawFrame(interacting: false);
            });
        }
        catch (Exception ex)
        {
            Logger.Warn(_("The overlay could not start: {0}", ex.Message));
            try { MacMainThread.Run(MacDisposeWindow); }
            catch { /* nothing more to give up */ }
            macWidth = 0;
            macHeight = 0;
            if (AR == null)
                AR = new ARRenderer(null); // null renderer, won't actually do anything
            return;
        }

        Logger.Info(_("The overlay is ready."));
        MacLoop();
    }

    /// <summary>
    ///  The render thread's loop. It keeps the time; everything that touches the
    ///  window or draws is sent to the main thread and waited for.
    /// </summary>
    private void MacLoop()
    {
        // Development and Mac/app-check.sh only: follow another process's window
        // instead of the game's, so that showing and drawing can be checked
        // without the game running.
        string? follow = Environment.GetEnvironmentVariable("ETS2LA_OVERLAY_FOLLOW");
        string[] processNames = string.IsNullOrWhiteSpace(follow)
            ? MacOverlayPlacement.GameProcessNames
            : new[] { follow.Trim() };

        bool shown = false;
        MacOverlayState? reported = null;
        (float, float, float, float) reportedView = default;
        bool visibilityReported = true;
        double shownAt = 0;
        double nextPlacementAt = 0;

        Stopwatch fs = Stopwatch.StartNew();
        double next = fs.Elapsed.TotalMilliseconds;

        while (!shutdown)
        {
            double start = fs.Elapsed.TotalMilliseconds;

            // About once a second: where is the game, and is it in front?
            if (start >= nextPlacementAt)
            {
                nextPlacementAt = start + 1000;
                bool wasShown = shown;
                MacOverlayState state = shown ? MacOverlayState.Showing : reported ?? MacOverlayState.GameNotRunning;
                try
                {
                    List<int> pids = MacSystem.PidsOf(processNames);
                    MacMainThread.Run(() => state = MacPlaceWindow(pids, wasShown));
                }
                catch (Exception ex)
                {
                    Logger.Error(_("Error placing the overlay: {0}", ex.Message));
                }

                shown = state == MacOverlayState.Showing;
                macShown = shown;
                if (!shown)
                {
                    // See MacOverlayPlacement.NextInteraction.
                    isInteracting = false;
                    hasInteracted = false;
                }

                // Said once per change, and again when the game's window changes
                // (it goes from a small launch window to full screen).
                var view = (macViewX, macViewY, macViewWidth, macViewHeight);
                if (state != reported || (shown && view != reportedView))
                {
                    var culture = System.Globalization.CultureInfo.InvariantCulture;
                    switch (state)
                    {
                        case MacOverlayState.Showing:
                            Logger.Info(_("The overlay is showing over the game ({0} x {1} points at {2},{3}; screen {4} x {5}, scale {6}; top inset {7}).",
                                ((int)macViewWidth).ToString(culture), ((int)macViewHeight).ToString(culture),
                                ((int)macViewX).ToString(culture), ((int)macViewY).ToString(culture),
                                ((int)macWidth).ToString(culture), ((int)macHeight).ToString(culture),
                                macScale.ToString("0.##", culture), ((int)macTopInset).ToString(culture)));
                            break;
                        case MacOverlayState.GameNotRunning:
                            Logger.Info(_("The overlay is hidden: the game is not running."));
                            break;
                        case MacOverlayState.GameNotInFront:
                            Logger.Info(_("The overlay is hidden: the game is not in front."));
                            break;
                        case MacOverlayState.GameHasNoWindow:
                            Logger.Info(_("The overlay is hidden: the game has no window on screen."));
                            break;
                    }

                    if (shown && !wasShown)
                    {
                        shownAt = start;
                        visibilityReported = false;
                    }
                    reported = state;
                    reportedView = view;
                }
            }

            if (!shown)
            {
                // Nothing to draw. Short naps, so that quitting is noticed quickly.
                Thread.Sleep(100);
                continue;
            }

            if (!visibilityReported && start - shownAt >= 2000)
            {
                visibilityReported = true;
                try
                {
                    bool visible = false;
                    MacMainThread.Run(() => visible = macWindow!.VisibleToSystem);
                    Logger.Info(_("The overlay is visible to macOS: {0}.", visible ? "yes" : "no"));
                }
                catch (Exception ex)
                {
                    Logger.Error(_("Error placing the overlay: {0}", ex.Message));
                }
            }

            int targetFramerate = Math.Max(1, (int)macRefreshRate);
            double interval = overlaySettings.LimitFramerate
                ? 1000.0 / Math.Max(1, overlaySettings.MaxFramerate)
                : 1000.0 / targetFramerate;

            if (next < start)
                next = start;
            next += interval;

            try
            {
                bool interacting = isInteracting;
                MacMainThread.Run(() =>
                {
                    macWindow!.AcceptsMouse = MacOverlayPlacement.AcceptsMouse(interacting, shown: true);
                    MacDrawFrame(interacting);
                });
            }
            catch (Exception ex)
            {
                Logger.Error(_("Error rendering overlay: {0}", ex.Message));
            }

            double remaining = next - fs.Elapsed.TotalMilliseconds;
            if (remaining > 1.0)
                Thread.Sleep((int)(remaining - 1));
            while (fs.Elapsed.TotalMilliseconds < next)
                Thread.SpinWait(10);

            frameTimes.Add((float)(fs.Elapsed.TotalMilliseconds - start));
            if (frameTimes.Count > targetFramerate) { frameTimes.RemoveAt(0); }

            remainingMs.Add(remaining);
            if (remainingMs.Count > targetFramerate) { remainingMs.RemoveAt(0); }
        }

        // The app is closing. Quitting runs on the main thread and does not wait
        // for this thread; if the main thread never gets to this, the process
        // ends and takes the window with it.
        try { MacMainThread.Run(MacDisposeWindow); }
        catch { /* closing anyway */ }
    }

    /// <summary>
    ///  Puts the overlay's window over the game's, or hides it. Main thread only.
    ///  Returns whether the overlay is shown now, and if not, why not.
    /// </summary>
    private MacOverlayState MacPlaceWindow(List<int> gamePids, bool wasShown)
    {
        MacOverlayWindow window = macWindow!;
        MacRect? game = MacOverlayPlacement.GameWindow(MacSystem.ListWindows(), gamePids, window.WindowNumber);
        List<MacScreen> screens = MacSystem.Screens();
        MacOverlayState state = screens.Count == 0
            ? MacOverlayState.GameHasNoWindow
            : MacOverlayPlacement.State(gamePids.Count > 0, gamePids.Contains(MacSystem.FrontAppPid()), game);

        if (state != MacOverlayState.Showing)
        {
            if (wasShown)
            {
                // A hidden overlay must not take clicks meant for what is on screen instead.
                window.AcceptsMouse = false;
                window.Hide();
            }
            return state;
        }

        // The primary screen's height turns the window list's coordinates into Cocoa's.
        MacRect frame = MacOverlayPlacement.ToCocoa(game!.Value, screens[0].Frame.Height);
        if (frame != window.Frame)
            window.SetFrame(frame);

        MacUseScreen(screens[MacOverlayPlacement.ScreenFor(frame, screens.Select(s => s.Frame).ToList())], frame);

        if (!wasShown)
            window.Show();
        return MacOverlayState.Showing;
    }

    /// <summary> Takes over the screen's measurements and where the window sits in it. </summary>
    private void MacUseScreen(MacScreen screen, MacRect windowFrame)
    {
        macScreenFrame = screen.Frame;
        macWidth = (float)screen.Frame.Width;
        macHeight = (float)screen.Frame.Height;
        macScale = (float)screen.Scale;
        macRefreshRate = screen.RefreshRate;
        (macViewX, macViewY) = MacOverlayPlacement.WindowOffsetInScreen(windowFrame, screen.Frame);
        macViewWidth = (float)windowFrame.Width;
        macViewHeight = (float)windowFrame.Height;
        macTopInset = (float)MacOverlayPlacement.TopInset(windowFrame, screen.Frame, screen.SafeAreaTop);
    }

    /// <summary>
    ///  Where ImGui keeps the panels' positions between runs. Its default is a
    ///  file in the working directory, which for an app started from Finder is
    ///  the root of the disk and cannot be written.
    /// </summary>
    private unsafe void MacUseSettingsFolder()
    {
        string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        if (string.IsNullOrEmpty(appData))
            return;

        string folder = Path.Combine(appData, "ETS2LA");
        Directory.CreateDirectory(folder);
        macIniPath = System.Runtime.InteropServices.Marshal.StringToCoTaskMemUTF8(Path.Combine(folder, "imgui.ini"));
        io.IniFilename = (byte*)macIniPath;
        // Written a second after a panel is moved, not five: nothing is written
        // when the app quits, the main thread is busy quitting then.
        io.IniSavingRate = 1.0f;
    }

    private void MacDisposeWindow()
    {
        macWindow?.Dispose();
        macWindow = null;
    }

    /// <summary>
    ///  Draws one frame. Main thread only. The same steps as the loop of the
    ///  other platforms, with ImGui's GLFW backend replaced by the lines that
    ///  tell ImGui the display size, the time and the mouse.
    /// </summary>
    private void MacDrawFrame(bool interacting)
    {
        MacOverlayWindow window = macWindow!;
        window.MakeCurrent();

        var (pixelsWide, pixelsHigh) = window.FramebufferSize;
        float width = Math.Max(1, macWidth);
        float height = Math.Max(1, macHeight);
        float viewWidth = Math.Max(1, macViewWidth);
        float viewHeight = Math.Max(1, macViewHeight);

        double now = macClock.Elapsed.TotalSeconds;
        float elapsed = (float)(now - macLastFrameAt);
        macLastFrameAt = now;

        io.DisplaySize = new Vector2(width, height);
        // Points to pixels: 2 on a Retina display. Read every frame, the window
        // can move to another display or the display's scale can change.
        io.DisplayFramebufferScale = new Vector2(pixelsWide / viewWidth, pixelsHigh / viewHeight);
        io.DeltaTime = elapsed > 0 && elapsed < 1 ? elapsed : 1f / 60f;

        if (interacting)
        {
            bgOpacityTarget = 0.5f;
            var (mouseX, mouseY) = window.MouseLocation();
            var (x, y) = MacOverlayPlacement.MouseInWindow(mouseX, mouseY, macScreenFrame);
            io.AddMousePosEvent(x, y);
            int buttons = window.PressedButtons();
            io.AddMouseButtonEvent(0, (buttons & 1) != 0);
            io.AddMouseButtonEvent(1, (buttons & 2) != 0);
            io.AddMouseButtonEvent(2, (buttons & 4) != 0);
            float scroll = window.TakeScroll();
            if (scroll != 0)
                io.AddMouseWheelEvent(0, scroll);
        }
        else
        {
            bgOpacityTarget = 0.0f;
            ImGui.GetPlatformIO().Viewports[0].Flags |= ImGuiViewportFlags.NoInputs;
            io.AddMousePosEvent(-float.MaxValue, -float.MaxValue);
            window.TakeScroll();
        }

        ImGuiImplOpenGL3.NewFrame();
        ImGui.NewFrame();

        gl.Viewport(0, 0, pixelsWide, pixelsHigh);

        try
        {
            if (AR == null)
                AR = new ARRenderer(gl);
            bool paused = GameTelemetry.Current.GetCurrentData().paused;
            if (overlaySettings.RenderAR && (!overlaySettings.DontRenderWhenPaused || !paused)) AR.Render();
        }
        catch (Exception ex)
        {
            Logger.Error(_("Error in AR rendering: {0}", ex.Message));
        }

        try { OnUIRender(); }
        catch (Exception ex)
        {
            Logger.Error(_("Error rendering overlay: {0}", ex.Message));
        }

        ImGui.Render();

        // ImGui laid everything out in the screen's coordinates. The window shows
        // the part of the screen it covers: all of it when the game is full screen.
        var drawData = ImGui.GetDrawData();
        drawData.DisplayPos = new Vector2(macViewX, macViewY);
        drawData.DisplaySize = new Vector2(viewWidth, viewHeight);

        gl.ClearColor(0f, 0f, 0f, bgOpacityTarget);
        gl.Clear(GLClearBufferMask.ColorBufferBit);

        // A panel placed in the world leaves the viewport at its own texture's size.
        gl.Viewport(0, 0, pixelsWide, pixelsHigh);
        try { AR.RenderShaders(); }
        catch (Exception ex)
        {
            Logger.Error(_("Error in AR OpenGL pass: {0}", ex.Message));
        }

        ImGuiImplOpenGL3.RenderDrawData(drawData);
        window.SwapBuffers();
    }
}
#endif
