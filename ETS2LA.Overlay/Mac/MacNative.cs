#if MACOS
using System.Runtime.InteropServices;

namespace ETS2LA.Overlay.Mac;

/// <summary>
///  The calls into macOS that the overlay needs: the Objective-C runtime, the
///  window list (CoreGraphics), CoreFoundation containers and the main dispatch
///  queue. On macOS the overlay does not use GLFW; see MacOverlayWindow.
/// </summary>
internal static class MacNative
{
    public const string ObjC = "/usr/lib/libobjc.dylib";
    public const string CoreGraphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
    public const string CoreFoundation = "/System/Library/Frameworks/CoreFoundation.framework/CoreFoundation";
    public const string AppKit = "/System/Library/Frameworks/AppKit.framework/AppKit";
    public const string LibSystem = "/usr/lib/libSystem.B.dylib";
    public const string OpenGL = "/System/Library/Frameworks/OpenGL.framework/OpenGL";

    [StructLayout(LayoutKind.Sequential)]
    public struct CGRect
    {
        public double X, Y, Width, Height;
        public CGRect(double x, double y, double width, double height) { X = x; Y = y; Width = width; Height = height; }
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct CGPoint { public double X, Y; }

    [StructLayout(LayoutKind.Sequential)]
    public struct NSEdgeInsets { public double Top, Left, Bottom, Right; }

    // AppKit's classes only exist once the framework is loaded. In the app the
    // window library has done that already; in the tests nothing has.
    private static readonly IntPtr appKit = NativeLibrary.Load(AppKit);

    [DllImport(ObjC)] private static extern IntPtr objc_getClass(string name);
    [DllImport(ObjC)] private static extern IntPtr sel_registerName(string name);

    public static IntPtr Class(string name)
    {
        _ = appKit;
        return objc_getClass(name);
    }

    public static IntPtr Sel(string name) => sel_registerName(name);

    // For giving a view of our own the few methods it needs.
    [DllImport(ObjC)] public static extern IntPtr objc_allocateClassPair(IntPtr superclass, string name, nint extraBytes);
    [DllImport(ObjC)] public static extern void objc_registerClassPair(IntPtr cls);
    [DllImport(ObjC)] [return: MarshalAs(UnmanagedType.U1)]
    public static extern bool class_addMethod(IntPtr cls, IntPtr selector, IntPtr implementation, string types);

    // objc_msgSend has no fixed signature; each shape that is used gets its own
    // declaration. On Apple Silicon structures of up to four doubles come back
    // through the same entry point as everything else.
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] public static extern IntPtr Send(IntPtr receiver, IntPtr selector);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] public static extern IntPtr Send(IntPtr receiver, IntPtr selector, IntPtr a);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] public static extern IntPtr Send(IntPtr receiver, IntPtr selector, IntPtr a, IntPtr b);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] public static extern IntPtr SendIndex(IntPtr receiver, IntPtr selector, nuint index);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] public static extern nint SendInt(IntPtr receiver, IntPtr selector);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] public static extern nuint SendUInt(IntPtr receiver, IntPtr selector);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] public static extern double SendDouble(IntPtr receiver, IntPtr selector);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] public static extern byte SendBool(IntPtr receiver, IntPtr selector);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] public static extern CGRect SendRect(IntPtr receiver, IntPtr selector);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] public static extern CGRect SendRect(IntPtr receiver, IntPtr selector, CGRect a);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] public static extern CGPoint SendPoint(IntPtr receiver, IntPtr selector);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] public static extern NSEdgeInsets SendInsets(IntPtr receiver, IntPtr selector);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] public static extern void SendVoid(IntPtr receiver, IntPtr selector);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] public static extern void SendVoid(IntPtr receiver, IntPtr selector, IntPtr a);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] public static extern void SendVoidBool(IntPtr receiver, IntPtr selector, byte a);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] public static extern void SendVoidInt(IntPtr receiver, IntPtr selector, nint a);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] public static extern void SendVoidUInt(IntPtr receiver, IntPtr selector, nuint a);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] public static extern void SendVoidRectBool(IntPtr receiver, IntPtr selector, CGRect a, byte b);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")] public static extern void SendVoidPointerInt(IntPtr receiver, IntPtr selector, IntPtr a, nint b);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] public static extern IntPtr SendInitFrame(IntPtr receiver, IntPtr selector, CGRect frame);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] public static extern IntPtr SendInitWindow(IntPtr receiver, IntPtr selector, CGRect contentRect, nuint styleMask, nuint backing, byte defer);

    public static IntPtr Send(IntPtr receiver, string selector) => Send(receiver, Sel(selector));
    public static bool Responds(IntPtr receiver, string selector)
        => receiver != IntPtr.Zero && SendRespondsTo(receiver, Sel("respondsToSelector:"), Sel(selector)) != 0;
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern byte SendRespondsTo(IntPtr receiver, IntPtr selector, IntPtr a);

    // The window list.
    public const uint kCGWindowListOptionAll = 0;
    public const uint kCGNullWindowID = 0;
    [DllImport(CoreGraphics)] public static extern IntPtr CGWindowListCopyWindowInfo(uint option, uint relativeToWindow);
    [DllImport(CoreGraphics)] [return: MarshalAs(UnmanagedType.U1)]
    public static extern bool CGRectMakeWithDictionaryRepresentation(IntPtr dictionary, out CGRect rect);

    public const int kCFNumberSInt32Type = 3;
    [DllImport(CoreFoundation)] public static extern nint CFArrayGetCount(IntPtr array);
    [DllImport(CoreFoundation)] public static extern IntPtr CFArrayGetValueAtIndex(IntPtr array, nint index);
    [DllImport(CoreFoundation)] public static extern IntPtr CFDictionaryGetValue(IntPtr dictionary, IntPtr key);
    [DllImport(CoreFoundation)] [return: MarshalAs(UnmanagedType.U1)]
    public static extern bool CFNumberGetValue(IntPtr number, int type, out int value);
    [DllImport(CoreFoundation)] [return: MarshalAs(UnmanagedType.U1)]
    public static extern bool CFBooleanGetValue(IntPtr boolean);
    [DllImport(CoreFoundation)] public static extern void CFRelease(IntPtr reference);

    /// <summary> The value of an exported constant that holds a pointer, such as a CFString key. </summary>
    public static IntPtr ExportedPointer(string library, string name)
        => Marshal.ReadIntPtr(NativeLibrary.GetExport(NativeLibrary.Load(library), name));

    /// <summary> The address of an exported symbol. </summary>
    public static IntPtr ExportedAddress(string library, string name)
        => NativeLibrary.GetExport(NativeLibrary.Load(library), name);

    // The main thread.
    [DllImport(LibSystem)] public static extern int pthread_main_np();
    [DllImport(LibSystem)] public static extern void dispatch_sync_f(IntPtr queue, IntPtr context, IntPtr work);
}
#endif
