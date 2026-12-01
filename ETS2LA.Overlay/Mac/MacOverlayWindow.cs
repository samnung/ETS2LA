#if MACOS
using System.Runtime.InteropServices;
using static ETS2LA.Overlay.Mac.MacNative;

namespace ETS2LA.Overlay.Mac;

/// <summary>
///  The overlay's window on macOS, with its OpenGL context.
///
///  The other platforms get both from GLFW. On macOS GLFW cannot be a guest in
///  an app whose main thread and app delegate belong to someone else (the app's
///  own window), so the overlay makes what it needs directly:
///
///   - a borderless, transparent panel of the non-activating kind: clicking it
///     in interaction mode must not bring ETS2LA to the front, because the game
///     takes its full-screen window off the screen when it loses the front;
///   - at a level above the game's full-screen window (which sits at level 25),
///     on every Space, allowed beside full-screen windows;
///   - with an OpenGL 3.2 core context whose surface is transparent.
///
///  Every member must be used on the main thread.
/// </summary>
internal sealed class MacOverlayWindow : IDisposable
{
    private const nuint StyleBorderless = 0;
    private const nuint StyleNonactivatingPanel = 1 << 7;
    private const nuint BackingBuffered = 2;
    // Can join all Spaces, stationary, ignores cycle, full-screen auxiliary.
    private const nuint CollectionBehavior = (1 << 0) | (1 << 4) | (1 << 6) | (1 << 8);
    private const nint AnimationBehaviorNone = 2;
    private const nuint OcclusionStateVisible = 1 << 1;

    // NSOpenGLPixelFormat attributes.
    private const uint PFADoubleBuffer = 5, PFAColorSize = 8, PFAAlphaSize = 11, PFAAccelerated = 73, PFAOpenGLProfile = 99;
    private const uint ProfileVersion3_2Core = 0x3200;
    // NSOpenGLContext parameters.
    private const nint ParameterSwapInterval = 222, ParameterSurfaceOpacity = 236;

    private const string ViewClassName = "ETS2LAOverlayView";

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void EventCallback(IntPtr self, IntPtr selector, IntPtr theEvent);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate byte EventBoolCallback(IntPtr self, IntPtr selector, IntPtr theEvent);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate byte BoolCallback(IntPtr self, IntPtr selector);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)] private delegate void VoidCallback(IntPtr self, IntPtr selector);

    // Held in fields: the Objective-C runtime keeps calling these for as long as the app runs.
    private static readonly EventCallback scrollWheel = ScrollWheel;
    private static readonly EventBoolCallback acceptsFirstMouse = (_, _, _) => 1;
    private static readonly BoolCallback wantsUpdateLayer = (_, _) => 1;
    private static readonly BoolCallback isOpaque = (_, _) => 0;
    private static readonly VoidCallback updateLayer = UpdateLayer;

    private static float pendingScroll;
    private static IntPtr currentContext;

    private IntPtr window;
    private IntPtr view;
    private IntPtr context;
    private bool? acceptsMouse;

    private MacOverlayWindow() { }

    public IntPtr Context => context;

    public static MacOverlayWindow Create()
    {
        var overlay = new MacOverlayWindow();
        var frame = new CGRect(0, 0, 640, 480);

        overlay.window = SendInitWindow(Send(Class("NSPanel"), "alloc"),
            Sel("initWithContentRect:styleMask:backing:defer:"),
            frame, StyleBorderless | StyleNonactivatingPanel, BackingBuffered, 0);
        if (overlay.window == IntPtr.Zero)
            throw new InvalidOperationException("macOS did not create the overlay's window.");

        IntPtr w = overlay.window;
        SendVoidBool(w, Sel("setReleasedWhenClosed:"), 0);
        SendVoidBool(w, Sel("setOpaque:"), 0);
        SendVoid(w, Sel("setBackgroundColor:"), Send(Class("NSColor"), "clearColor"));
        SendVoidBool(w, Sel("setHasShadow:"), 0);
        SendVoidInt(w, Sel("setLevel:"), MacOverlayPlacement.WindowLevel);
        SendVoidUInt(w, Sel("setCollectionBehavior:"), CollectionBehavior);
        SendVoidInt(w, Sel("setAnimationBehavior:"), AnimationBehaviorNone);
        SendVoidBool(w, Sel("setIgnoresMouseEvents:"), 1);
        // A panel hides itself when its app is not in front. This one is only
        // ever wanted while another app, the game, is in front.
        SendVoidBool(w, Sel("setHidesOnDeactivate:"), 0);
        SendVoidBool(w, Sel("setCanHide:"), 0);
        SendVoidBool(w, Sel("setBecomesKeyOnlyIfNeeded:"), 1);

        overlay.view = SendInitFrame(Send(ViewClass(), "alloc"), Sel("initWithFrame:"), frame);
        if (overlay.view == IntPtr.Zero)
            throw new InvalidOperationException("macOS did not create the overlay's view.");
        // Draw at the display's full resolution on Retina displays.
        SendVoidBool(overlay.view, Sel("setWantsBestResolutionOpenGLSurface:"), 1);
        SendVoid(w, Sel("setContentView:"), overlay.view);

        overlay.context = CreateContext();
        currentContext = overlay.context;
        SendVoid(overlay.context, Sel("setView:"), overlay.view);
        SetParameter(overlay.context, ParameterSurfaceOpacity, 0);
        SetParameter(overlay.context, ParameterSwapInterval, 0);
        overlay.MakeCurrent();
        SendVoid(overlay.context, Sel("update"));
        return overlay;
    }

    private static IntPtr CreateContext()
    {
        uint[] attributes =
        {
            PFAOpenGLProfile, ProfileVersion3_2Core,
            PFAColorSize, 24,
            PFAAlphaSize, 8,
            PFADoubleBuffer,
            PFAAccelerated,
            0,
        };
        var pinned = GCHandle.Alloc(attributes, GCHandleType.Pinned);
        try
        {
            IntPtr format = Send(Send(Class("NSOpenGLPixelFormat"), "alloc"), Sel("initWithAttributes:"), pinned.AddrOfPinnedObject());
            if (format == IntPtr.Zero)
                throw new InvalidOperationException("macOS has no OpenGL 3.2 pixel format with transparency for the overlay.");

            IntPtr created = Send(Send(Class("NSOpenGLContext"), "alloc"), Sel("initWithFormat:shareContext:"), format, IntPtr.Zero);
            SendVoid(format, Sel("release"));
            if (created == IntPtr.Zero)
                throw new InvalidOperationException("macOS did not create an OpenGL context for the overlay.");
            return created;
        }
        finally
        {
            pinned.Free();
        }
    }

    private static void SetParameter(IntPtr context, nint parameter, int value)
    {
        int[] values = { value };
        var pinned = GCHandle.Alloc(values, GCHandleType.Pinned);
        try { SendVoidPointerInt(context, Sel("setValues:forParameter:"), pinned.AddrOfPinnedObject(), parameter); }
        finally { pinned.Free(); }
    }

    /// <summary>
    ///  A plain view with the few methods the overlay needs: it counts wheel
    ///  movement, takes the first click without a click-to-focus, and keeps the
    ///  OpenGL surface in step with the view when the system redraws it.
    /// </summary>
    private static IntPtr ViewClass()
    {
        IntPtr existing = Class(ViewClassName);
        if (existing != IntPtr.Zero)
            return existing;

        IntPtr cls = objc_allocateClassPair(Class("NSView"), ViewClassName, 0);
        if (cls == IntPtr.Zero)
            throw new InvalidOperationException("macOS did not create the overlay's view class.");

        class_addMethod(cls, Sel("scrollWheel:"), Marshal.GetFunctionPointerForDelegate(scrollWheel), "v@:@");
        class_addMethod(cls, Sel("acceptsFirstMouse:"), Marshal.GetFunctionPointerForDelegate(acceptsFirstMouse), "B@:@");
        class_addMethod(cls, Sel("wantsUpdateLayer"), Marshal.GetFunctionPointerForDelegate(wantsUpdateLayer), "B@:");
        class_addMethod(cls, Sel("isOpaque"), Marshal.GetFunctionPointerForDelegate(isOpaque), "B@:");
        class_addMethod(cls, Sel("updateLayer"), Marshal.GetFunctionPointerForDelegate(updateLayer), "v@:");
        objc_registerClassPair(cls);
        return cls;
    }

    private static void ScrollWheel(IntPtr self, IntPtr selector, IntPtr theEvent)
    {
        try
        {
            double delta = SendDouble(theEvent, Sel("scrollingDeltaY"));
            // Trackpads report in points, wheels in lines.
            if (SendBool(theEvent, Sel("hasPreciseScrollingDeltas")) != 0)
                delta *= 0.1;
            pendingScroll += (float)delta;
        }
        catch { /* never let an exception travel into AppKit */ }
    }

    private static void UpdateLayer(IntPtr self, IntPtr selector)
    {
        try
        {
            if (currentContext != IntPtr.Zero)
                SendVoid(currentContext, Sel("update"));
        }
        catch { /* never let an exception travel into AppKit */ }
    }

    public int WindowNumber => (int)SendInt(window, Sel("windowNumber"));

    /// <summary> The window's frame in Cocoa coordinates. </summary>
    public MacRect Frame
    {
        get
        {
            CGRect frame = SendRect(window, Sel("frame"));
            return new MacRect(frame.X, frame.Y, frame.Width, frame.Height);
        }
    }

    /// <summary> Moves and sizes the window, and the OpenGL surface with it. </summary>
    public void SetFrame(MacRect cocoa)
    {
        SendVoidRectBool(window, Sel("setFrame:display:"), new CGRect(cocoa.X, cocoa.Y, cocoa.Width, cocoa.Height), 1);
        SendVoid(context, Sel("update"));
    }

    /// <summary> Puts the window on screen without making ETS2LA the front app. </summary>
    public void Show()
    {
        SendVoid(window, Sel("orderFrontRegardless"));
        SendVoid(context, Sel("update"));
    }

    public void Hide() => SendVoid(window, Sel("orderOut:"), IntPtr.Zero);

    /// <summary> False: clicks go through to whatever is underneath. </summary>
    public bool AcceptsMouse
    {
        set
        {
            if (acceptsMouse == value) return;
            acceptsMouse = value;
            SendVoidBool(window, Sel("setIgnoresMouseEvents:"), (byte)(value ? 0 : 1));
        }
    }

    /// <summary> Whether macOS considers the window visible (on screen and not fully covered). </summary>
    public bool VisibleToSystem => (SendUInt(window, Sel("occlusionState")) & OcclusionStateVisible) != 0;

    /// <summary> The drawing surface's size in pixels: the view's size times the display's scale. </summary>
    public (int Width, int Height) FramebufferSize
    {
        get
        {
            CGRect bounds = SendRect(view, Sel("bounds"));
            CGRect pixels = SendRect(view, Sel("convertRectToBacking:"), bounds);
            return ((int)Math.Round(pixels.Width), (int)Math.Round(pixels.Height));
        }
    }

    public void MakeCurrent() => SendVoid(context, Sel("makeCurrentContext"));

    public bool IsCurrent => Send(Class("NSOpenGLContext"), "currentContext") == context;

    public void SwapBuffers() => SendVoid(context, Sel("flushBuffer"));

    public void SetSwapInterval(int interval) => SetParameter(context, ParameterSwapInterval, interval);

    /// <summary> Where the mouse is, in Cocoa screen coordinates. </summary>
    public (double X, double Y) MouseLocation()
    {
        CGPoint point = SendPoint(Class("NSEvent"), Sel("mouseLocation"));
        return (point.X, point.Y);
    }

    /// <summary> Bit 0: left button, bit 1: right, bit 2: middle. </summary>
    public int PressedButtons() => (int)SendUInt(Class("NSEvent"), Sel("pressedMouseButtons"));

    /// <summary> Wheel movement since the last call. </summary>
    public float TakeScroll()
    {
        float scroll = pendingScroll;
        pendingScroll = 0;
        return scroll;
    }

    public void Dispose()
    {
        if (window == IntPtr.Zero)
            return;

        if (currentContext == context)
            currentContext = IntPtr.Zero;
        if (context != IntPtr.Zero)
        {
            SendVoid(Class("NSOpenGLContext"), Sel("clearCurrentContext"));
            SendVoid(context, Sel("clearDrawable"));
            SendVoid(context, Sel("release"));
            context = IntPtr.Zero;
        }
        SendVoid(window, Sel("orderOut:"), IntPtr.Zero);
        SendVoid(window, Sel("close"));
        SendVoid(window, Sel("release"));
        window = IntPtr.Zero;
        view = IntPtr.Zero;
    }
}
#endif
