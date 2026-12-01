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

    // The overlay's size in points, and what goes with it. Read by OverlayWidth,
    // OverlayHeight and OverlayMonitorRefreshRate.
    private float macWidth;
    private float macHeight;
    private float macRefreshRate = 60;
    // How far things pinned to the top edge are moved down to clear the notch.
    private float macTopInset;
    // Pixels per point of the display the overlay is on.
    private float macScale = 1;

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

                // One whole frame into the window while it is still hidden: if
                // ImGui, the renderer or the context cannot work, this is where
                // it shows, before anything is put over the game. It also creates
                // the road-drawing renderer, which plugins register with as soon
                // as they are enabled, long before the game may be in front.
                macWidth = (float)macWindow.Frame.Width;
                macHeight = (float)macWindow.Frame.Height;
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
                try
                {
                    List<int> pids = MacSystem.PidsOf(processNames);
                    MacMainThread.Run(() => shown = MacPlaceWindow(pids, wasShown));
                }
                catch (Exception ex)
                {
                    Logger.Error(_("Error placing the overlay: {0}", ex.Message));
                }

                if (shown && !wasShown)
                {
                    Logger.Info(_("The overlay is showing over the game ({0} x {1} points, scale {2}).",
                        ((int)macWidth).ToString(), ((int)macHeight).ToString(), macScale.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)));
                    shownAt = start;
                    visibilityReported = false;
                }
                else if (!shown && wasShown)
                {
                    Logger.Info(_("The overlay is hidden: the game is not in front."));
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
    ///  Returns whether the overlay is shown now.
    /// </summary>
    private bool MacPlaceWindow(List<int> gamePids, bool wasShown)
    {
        MacOverlayWindow window = macWindow!;
        MacRect? game = MacOverlayPlacement.GameWindow(MacSystem.ListWindows(), gamePids, window.WindowNumber);
        List<MacScreen> screens = MacSystem.Screens();
        bool show = screens.Count > 0
            && MacOverlayPlacement.ShouldShow(gamePids.Contains(MacSystem.FrontAppPid()), game);

        if (!show)
        {
            if (wasShown)
            {
                // A hidden overlay must not take clicks meant for what is on screen instead.
                window.AcceptsMouse = false;
                window.Hide();
            }
            return false;
        }

        // The primary screen's height turns the window list's coordinates into Cocoa's.
        MacRect frame = MacOverlayPlacement.ToCocoa(game!.Value, screens[0].Frame.Height);
        if (frame != window.Frame)
            window.SetFrame(frame);

        MacScreen screen = screens[MacOverlayPlacement.ScreenFor(frame, screens.Select(s => s.Frame).ToList())];
        macWidth = (float)frame.Width;
        macHeight = (float)frame.Height;
        macScale = (float)screen.Scale;
        macRefreshRate = screen.RefreshRate;
        macTopInset = (float)MacOverlayPlacement.TopInset(frame, screen.Frame, screen.SafeAreaTop);

        if (!wasShown)
            window.Show();
        return true;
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

        double now = macClock.Elapsed.TotalSeconds;
        float elapsed = (float)(now - macLastFrameAt);
        macLastFrameAt = now;

        io.DisplaySize = new Vector2(width, height);
        // Points to pixels: 2 on a Retina display. Read every frame, the window
        // can move to another display or the display's scale can change.
        io.DisplayFramebufferScale = new Vector2(pixelsWide / width, pixelsHigh / height);
        io.DeltaTime = elapsed > 0 && elapsed < 1 ? elapsed : 1f / 60f;

        if (interacting)
        {
            bgOpacityTarget = 0.5f;
            var (mouseX, mouseY) = window.MouseLocation();
            var (x, y) = MacOverlayPlacement.MouseInWindow(mouseX, mouseY, window.Frame);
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

        gl.ClearColor(0f, 0f, 0f, bgOpacityTarget);
        gl.Clear(GLClearBufferMask.ColorBufferBit);

        // A panel placed in the world leaves the viewport at its own texture's size.
        gl.Viewport(0, 0, pixelsWide, pixelsHigh);
        try { AR.RenderShaders(); }
        catch (Exception ex)
        {
            Logger.Error(_("Error in AR OpenGL pass: {0}", ex.Message));
        }

        ImGuiImplOpenGL3.RenderDrawData(ImGui.GetDrawData());
        window.SwapBuffers();
    }
}
#endif
