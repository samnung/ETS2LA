#if MACOS
using System.Runtime.InteropServices;

namespace ETS2LA.UI.Mac;

/// <summary>
///  Closing and quitting on macOS.
///
///  The window library does not let a close be cancelled on macOS (it only hears
///  about a window that is already closing), and after the last window has closed
///  AppKit ends the process from inside its own event loop: the code that follows
///  the window's run call never runs, and .NET's process-exit event is not raised.
///
///  So two methods are added to the window library's delegate classes through the
///  Objective-C runtime:
///   - windowShouldClose:          asks before the window closes, and can say no.
///   - applicationShouldTerminate: runs ETS2LA's shutdown on every way out that goes
///                                 through AppKit: window closed, Quit, Dock, log out.
/// </summary>
internal static class MacAppLifecycle
{
    private const string ObjC = "/usr/lib/libobjc.dylib";

    [DllImport(ObjC)] private static extern IntPtr objc_getClass(string name);
    [DllImport(ObjC)] private static extern IntPtr sel_registerName(string name);
    [DllImport(ObjC)] [return: MarshalAs(UnmanagedType.U1)]
    private static extern bool class_addMethod(IntPtr cls, IntPtr selector, IntPtr implementation, string types);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern IntPtr Send(IntPtr receiver, IntPtr selector);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern void SendVoid(IntPtr receiver, IntPtr selector, IntPtr a);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern IntPtr SendIndex(IntPtr receiver, IntPtr selector, nuint index);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern nuint SendCount(IntPtr receiver, IntPtr selector);

    private const nuint NSTerminateNow = 1;

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate byte ShouldCloseCallback(IntPtr self, IntPtr selector, IntPtr sender);
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate nuint ShouldTerminateCallback(IntPtr self, IntPtr selector, IntPtr sender);

    // Held in fields: the Objective-C runtime keeps calling these for as long as the app runs.
    private static readonly ShouldCloseCallback shouldClose = WindowShouldClose;
    private static readonly ShouldTerminateCallback shouldTerminate = ApplicationShouldTerminate;

    /// <summary> Asked before the window closes. True lets it close. Not set: it closes. </summary>
    public static Func<bool>? ConfirmClose { get; set; }

    /// <summary> Run once, on the main thread, just before the process ends. </summary>
    public static Action? BeforeExit { get; set; }

    private static bool hooksAdded;
    private static int beforeExitRan;

    private static IntPtr Selector(string name) => sel_registerName(name);

    /// <summary>
    ///  Adds the two methods. False when the window library's classes are not
    ///  loaded yet; call again later in that case.
    /// </summary>
    public static bool AddHooks()
    {
        if (hooksAdded)
            return true;

        IntPtr windowDelegate = objc_getClass("WindowDelegate");
        IntPtr appDelegate = objc_getClass("AppDelegate");
        if (windowDelegate == IntPtr.Zero || appDelegate == IntPtr.Zero)
            return false;

        // Type encodings: BOOL / NSUInteger return, self, _cmd, one object argument.
        class_addMethod(windowDelegate, Selector("windowShouldClose:"),
            Marshal.GetFunctionPointerForDelegate(shouldClose), "B@:@");
        class_addMethod(appDelegate, Selector("applicationShouldTerminate:"),
            Marshal.GetFunctionPointerForDelegate(shouldTerminate), "Q@:@");

        hooksAdded = true;
        return true;
    }

    /// <summary>
    ///  AppKit notes what a delegate can do at the moment the delegate is set.
    ///  Setting the delegates again makes it notice methods added afterwards.
    ///  Main thread only.
    /// </summary>
    public static void RefreshDelegates()
    {
        IntPtr app = Send(objc_getClass("NSApplication"), Selector("sharedApplication"));
        if (app == IntPtr.Zero)
            return;

        Reset(app);

        IntPtr windows = Send(app, Selector("windows"));
        nuint count = windows == IntPtr.Zero ? 0 : SendCount(windows, Selector("count"));
        for (nuint i = 0; i < count; i++)
            Reset(SendIndex(windows, Selector("objectAtIndex:"), i));

        static void Reset(IntPtr owner)
        {
            IntPtr current = Send(owner, Selector("delegate"));
            if (current == IntPtr.Zero)
                return;
            SendVoid(owner, Selector("setDelegate:"), IntPtr.Zero);
            SendVoid(owner, Selector("setDelegate:"), current);
        }
    }

    /// <summary> Runs <see cref="BeforeExit"/> if it has not run yet. Never throws. </summary>
    public static void RunBeforeExit()
    {
        if (Interlocked.Exchange(ref beforeExitRan, 1) != 0)
            return;
        try { BeforeExit?.Invoke(); }
        catch (Exception ex) { ETS2LA.Logging.Logger.Warn("Shutting down did not finish cleanly: " + ex.Message); }
    }

    private static byte WindowShouldClose(IntPtr self, IntPtr selector, IntPtr sender)
    {
        try { return (ConfirmClose?.Invoke() ?? true) ? (byte)1 : (byte)0; }
        catch { return 1; } // Never leave the user with a window that cannot be closed.
    }

    private static nuint ApplicationShouldTerminate(IntPtr self, IntPtr selector, IntPtr sender)
    {
        RunBeforeExit();
        return NSTerminateNow;
    }
}
#endif
