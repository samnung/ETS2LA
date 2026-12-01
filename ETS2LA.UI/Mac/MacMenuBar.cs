#if MACOS
using System.Runtime.InteropServices;

namespace ETS2LA.UI.Mac;

/// <summary>
///  Builds the Mac app's menu bar from <see cref="MacMenuLayout"/>, replacing the
///  minimal one the window library creates. The window library has no API for
///  menus, so this talks to AppKit through the Objective-C runtime.
///  Must run on the main thread, after the window exists.
/// </summary>
internal static class MacMenuBar
{
    private const string ObjC = "/usr/lib/libobjc.dylib";

    [DllImport(ObjC)] private static extern IntPtr objc_getClass(string name);
    [DllImport(ObjC)] private static extern IntPtr sel_registerName(string name);

    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern IntPtr Send(IntPtr receiver, IntPtr selector);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern IntPtr Send(IntPtr receiver, IntPtr selector, IntPtr a);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern IntPtr Send(IntPtr receiver, IntPtr selector, IntPtr a, IntPtr b, IntPtr c);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern IntPtr SendIndex(IntPtr receiver, IntPtr selector, nuint index);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern nuint SendCount(IntPtr receiver, IntPtr selector);
    [DllImport(ObjC, EntryPoint = "objc_msgSend")] private static extern void SendMask(IntPtr receiver, IntPtr selector, nuint mask);

    // NSEventModifierFlags
    private const nuint Shift = 1 << 17;
    private const nuint Control = 1 << 18;
    private const nuint Option = 1 << 19;
    private const nuint Command = 1 << 20;

    private static IntPtr Class(string name) => objc_getClass(name);
    private static IntPtr Selector(string name) => sel_registerName(name);

    private static IntPtr NSString(string text)
    {
        IntPtr utf8 = Marshal.StringToCoTaskMemUTF8(text);
        try { return Send(Class("NSString"), Selector("stringWithUTF8String:"), utf8); }
        finally { Marshal.FreeCoTaskMem(utf8); }
    }

    private static IntPtr NewMenu(string title) =>
        Send(Send(Class("NSMenu"), Selector("alloc")), Selector("initWithTitle:"), NSString(title));

    private static IntPtr NewItem(string title, string? action, string key) =>
        Send(Send(Class("NSMenuItem"), Selector("alloc")), Selector("initWithTitle:action:keyEquivalent:"),
            NSString(title), action == null ? IntPtr.Zero : Selector(action), NSString(key));

    public static void Install(string appName)
    {
        IntPtr app = Send(Class("NSApplication"), Selector("sharedApplication"));
        if (app == IntPtr.Zero)
            return;

        IntPtr windows = Send(app, Selector("windows"));
        IntPtr window = windows != IntPtr.Zero && SendCount(windows, Selector("count")) > 0
            ? SendIndex(windows, Selector("objectAtIndex:"), 0)
            : IntPtr.Zero;

        IntPtr menuBar = NewMenu("");
        IntPtr windowMenu = IntPtr.Zero;

        foreach (MacMenu menu in MacMenuLayout.Build(appName))
        {
            IntPtr submenu = NewMenu(menu.Title);
            foreach (MacMenuItem entry in menu.Items)
            {
                IntPtr item;
                if (entry.IsSeparator)
                {
                    item = Send(Class("NSMenuItem"), Selector("separatorItem"));
                }
                else
                {
                    item = NewItem(entry.Title, entry.Selector, entry.Key);

                    nuint mask = Command;
                    if (entry.Shift) mask |= Shift;
                    if (entry.Option) mask |= Option;
                    if (entry.Control) mask |= Control;
                    SendMask(item, Selector("setKeyEquivalentModifierMask:"), mask);

                    // No target means "whatever has the focus", which is what Edit items need.
                    IntPtr target = entry.Target switch
                    {
                        MacMenuTarget.Application => app,
                        MacMenuTarget.Window => window,
                        _ => IntPtr.Zero
                    };
                    if (target != IntPtr.Zero)
                        Send(item, Selector("setTarget:"), target);
                }
                Send(submenu, Selector("addItem:"), item);
            }

            IntPtr holder = NewItem(menu.Title, null, "");
            Send(holder, Selector("setSubmenu:"), submenu);
            Send(menuBar, Selector("addItem:"), holder);

            if (menu.Title == "Window")
                windowMenu = submenu;
        }

        Send(app, Selector("setMainMenu:"), menuBar);
        if (windowMenu != IntPtr.Zero)
            Send(app, Selector("setWindowsMenu:"), windowMenu);
    }
}
#endif
