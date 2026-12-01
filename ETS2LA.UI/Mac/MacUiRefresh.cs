#if MACOS
namespace ETS2LA.UI.Mac;

/// <summary>
///  Asking the window to redraw from a thread that must not wait for it.
///
///  On macOS a redraw request made from a background thread can wait for the
///  main thread. The logger calls its listeners while holding its lock, and the
///  overlay draws on the main thread there, where it (or a plugin's panel) may
///  log. A log listener that waited for the main thread would hold the lock the
///  main thread is waiting for: neither would ever continue, and the app could
///  not even be quit. So listeners hand the request over and return at once.
/// </summary>
internal static class MacUiRefresh
{
    public static void Later(Func<Task> refresh)
    {
        _ = Task.Run(async () =>
        {
            // The page may be gone by the time this runs.
            try { await refresh(); }
            catch { }
        });
    }
}
#endif
