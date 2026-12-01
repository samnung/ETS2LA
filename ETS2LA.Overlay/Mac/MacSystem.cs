#if MACOS
using System.Diagnostics;
using static ETS2LA.Overlay.Mac.MacNative;

namespace ETS2LA.Overlay.Mac;

/// <summary> One display. The frame is in Cocoa coordinates (origin bottom-left of the primary screen). </summary>
internal readonly record struct MacScreen(MacRect Frame, double SafeAreaTop, double Scale, int RefreshRate);

/// <summary>
///  What the overlay asks macOS about its surroundings: which windows exist,
///  which app is in front, which screens there are. None of it needs the main
///  thread, a running event loop or any permission: the window list gives
///  position, size, level and owner to everyone (only window titles are protected).
/// </summary>
internal static class MacSystem
{
    private static readonly IntPtr keyNumber = ExportedPointer(CoreGraphics, "kCGWindowNumber");
    private static readonly IntPtr keyOwnerPid = ExportedPointer(CoreGraphics, "kCGWindowOwnerPID");
    private static readonly IntPtr keyLayer = ExportedPointer(CoreGraphics, "kCGWindowLayer");
    private static readonly IntPtr keyOnScreen = ExportedPointer(CoreGraphics, "kCGWindowIsOnscreen");
    private static readonly IntPtr keyBounds = ExportedPointer(CoreGraphics, "kCGWindowBounds");

    /// <summary> Every window the system lists, on screen or not. </summary>
    public static List<MacWindowInfo> ListWindows()
    {
        var result = new List<MacWindowInfo>();
        IntPtr list = CGWindowListCopyWindowInfo(kCGWindowListOptionAll, kCGNullWindowID);
        if (list == IntPtr.Zero)
            return result;

        try
        {
            nint count = CFArrayGetCount(list);
            for (nint i = 0; i < count; i++)
            {
                IntPtr window = CFArrayGetValueAtIndex(list, i);
                if (window == IntPtr.Zero)
                    continue;

                IntPtr boundsValue = CFDictionaryGetValue(window, keyBounds);
                CGRect bounds = default;
                if (boundsValue != IntPtr.Zero)
                    CGRectMakeWithDictionaryRepresentation(boundsValue, out bounds);

                // A window that is not on screen simply has no such entry.
                IntPtr onScreenValue = CFDictionaryGetValue(window, keyOnScreen);

                result.Add(new MacWindowInfo(
                    WindowNumber: Number(window, keyNumber),
                    OwnerPid: Number(window, keyOwnerPid),
                    Layer: Number(window, keyLayer),
                    OnScreen: onScreenValue != IntPtr.Zero && CFBooleanGetValue(onScreenValue),
                    Bounds: new MacRect(bounds.X, bounds.Y, bounds.Width, bounds.Height)));
            }
        }
        finally
        {
            CFRelease(list);
        }
        return result;
    }

    private static int Number(IntPtr dictionary, IntPtr key)
    {
        IntPtr value = CFDictionaryGetValue(dictionary, key);
        return value != IntPtr.Zero && CFNumberGetValue(value, kCFNumberSInt32Type, out int number) ? number : 0;
    }

    /// <summary> The process whose app is in front; 0 when the system does not say. </summary>
    public static int FrontAppPid()
    {
        IntPtr workspace = Send(Class("NSWorkspace"), "sharedWorkspace");
        if (workspace == IntPtr.Zero)
            return 0;
        IntPtr app = Send(workspace, "frontmostApplication");
        return app == IntPtr.Zero ? 0 : (int)SendInt(app, Sel("processIdentifier"));
    }

    public static List<int> PidsOf(IEnumerable<string> processNames)
    {
        var pids = new List<int>();
        foreach (string name in processNames)
        {
            foreach (Process process in Process.GetProcessesByName(name))
            {
                pids.Add(process.Id);
                process.Dispose();
            }
        }
        return pids;
    }

    /// <summary> The displays, the primary one (whose origin is 0,0) first. </summary>
    public static List<MacScreen> Screens()
    {
        var result = new List<MacScreen>();
        IntPtr screens = Send(Class("NSScreen"), "screens");
        if (screens == IntPtr.Zero)
            return result;

        nuint count = SendUInt(screens, Sel("count"));
        for (nuint i = 0; i < count; i++)
        {
            IntPtr screen = SendIndex(screens, Sel("objectAtIndex:"), i);
            CGRect frame = SendRect(screen, Sel("frame"));
            // The strip the notch cuts into; zero on displays without one.
            double safeTop = Responds(screen, "safeAreaInsets") ? SendInsets(screen, Sel("safeAreaInsets")).Top : 0;
            double scale = SendDouble(screen, Sel("backingScaleFactor"));
            int refresh = Responds(screen, "maximumFramesPerSecond") ? (int)SendInt(screen, Sel("maximumFramesPerSecond")) : 60;

            result.Add(new MacScreen(
                new MacRect(frame.X, frame.Y, frame.Width, frame.Height),
                safeTop, scale, refresh > 0 ? refresh : 60));
        }
        return result;
    }
}
#endif
