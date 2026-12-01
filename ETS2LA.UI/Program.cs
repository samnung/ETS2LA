using System;
using System.Runtime.InteropServices;
using Microsoft.Extensions.DependencyInjection;
using Photino.Blazor;
using Photino.NET;

namespace ETS2LA.UI;

public class UserInterface
{
    private static readonly Lazy<UserInterface> _instance = new(() => new UserInterface());
    public static UserInterface Current => _instance.Value;

    public PhotinoWindow Window { get; private set; }

#if MACOS
    /// <summary>
    ///  Set before closing the window from code, so that the closing question is not asked again.
    /// </summary>
    public bool CloseAlreadyConfirmed { get; set; }

    /// <summary>
    ///  Run on the main thread just before the process ends. On macOS that happens
    ///  inside <see cref="Start"/>, which then never returns.
    /// </summary>
    public Action? BeforeExit { get; set; }
#endif
    
    #if LINUX
        [DllImport("libc", EntryPoint = "setenv", CallingConvention = CallingConvention.Cdecl)]
        private static extern int SetNativeEnv(string name, string value, int overwrite);
    #endif

    [STAThread]
    public static void Start(string[] args)
    {
        var iconPath = "wwwroot/favicon.ico";
        #if LINUX
            if (!WindowSettings.Current.AllowWayland)
            {
                SetNativeEnv("GDK_BACKEND", "x11", 1);
            }
            SetNativeEnv("WEBKIT_DISABLE_DMABUF_RENDERER", "1", 1);
            SetNativeEnv("WEBKIT_FORCE_COMPOSITING_MODE", "1", 1);

            var baseDir = AppDomain.CurrentDomain.BaseDirectory;
            iconPath = Path.Combine(baseDir, "wwwroot", "favicon.ico");
        #elif MACOS
            iconPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "wwwroot", "favicon.ico");
        #endif

        var appBuilder = PhotinoBlazorAppBuilder.CreateDefault(args);

        // mounted into <div id="app"> inside wwwroot/index.html.
        appBuilder.RootComponents.Add<App>("#app");
        var app = appBuilder.Build();

        app.MainWindow
            .SetTitle("ETS2LA")
            .SetUserAgent("ETS2LA/3.X.X")
            .SetIconFile(iconPath)
            .SetUseOsDefaultSize(false)
            .SetUseOsDefaultLocation(false)
            .SetMinSize(800, 600)
            .SetSize(WindowSettings.Current.Width, WindowSettings.Current.Height)
            .SetLogVerbosity(0)
            // Want to see a weird bug? Uncomment this line on Windows and make
            // the window larger. Bizarre 'innit!
            //.SetTransparent(true)
            .SetZoom(WindowSettings.Current.Zoom)
            .RegisterWebMessageReceivedHandler((sender, e) => IPC.HandleMessage(e, sender, app))
            #if DEBUG
            .SetDevToolsEnabled(true)
            #endif
            .SetChromeless(!WindowChrome.UsesSystemFrame);

        app.MainWindow.Center();
        app.MainWindow.SetTopMost(WindowSettings.Current.StayOnTop);

        Current.Window = app.MainWindow;
        #if MACOS
            // The system's close button, Close and Quit all end ETS2LA, so they ask first,
            // like ETS2LA's own close button does on the other platforms. (A restart
            // closes the window itself and has already been agreed to.)
            Mac.MacAppLifecycle.ConfirmClose = () => Current.CloseAlreadyConfirmed || IPC.ConfirmClose(app.MainWindow);

            // On macOS the process ends inside app.Run() below, so whatever has to
            // happen on the way out happens here instead of after it.
            Mac.MacAppLifecycle.BeforeExit = () =>
            {
                WindowSettings.Current.Save();
                Current.BeforeExit?.Invoke();
            };
            Mac.MacAppLifecycle.AddHooks();

            // Once the window exists: make AppKit notice the hooks, and put up the
            // standard menu bar. Neither is worth failing the start over.
            app.MainWindow.RegisterWindowCreatedHandler((sender, e) => app.MainWindow.Invoke(() =>
            {
                try
                {
                    if (Mac.MacAppLifecycle.AddHooks())
                        Mac.MacAppLifecycle.RefreshDelegates();
                    else
                        ETS2LA.Logging.Logger.Warn("Closing ETS2LA cannot be intercepted: the window library's classes were not found.");
                    Mac.MacMenuBar.Install("ETS2LA");
                }
                catch (Exception ex) { ETS2LA.Logging.Logger.Warn("The window could not be fully set up: " + ex.Message); }
            }));
        #endif
        Current.Window.WindowSizeChanged += (sender, e) => {
            WindowSettings.Current.Width = e.Width;
            WindowSettings.Current.Height = e.Height;
        };
        Current.Window.WindowLocationChanged += (sender, e) => {
            // TODO: Figure out why this saves incorrect values, then .SetLocation() at startup again.
            WindowSettings.Current.X = e.X;
            WindowSettings.Current.Y = e.Y;
        };
        
        // blocking until window is closed.
        app.Run();
        WindowSettings.Current.Save();
    }
}