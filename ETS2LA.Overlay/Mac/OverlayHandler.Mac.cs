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
