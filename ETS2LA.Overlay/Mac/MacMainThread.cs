#if MACOS
using System.Runtime.ExceptionServices;
using System.Runtime.InteropServices;

namespace ETS2LA.Overlay.Mac;

/// <summary>
///  Runs work on the app's main thread. macOS only lets windows be created and
///  handled there, and the app's own window holds that thread for as long as the
///  app runs, so the overlay sends each piece of window work over and waits.
///
///  Never call Run while the main thread is waiting for the calling thread:
///  neither would ever continue.
/// </summary>
internal static class MacMainThread
{
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void WorkCallback(IntPtr context);

    // Held in a field: the system calls it for as long as the app runs.
    private static readonly WorkCallback callback = RunWork;
    private static readonly IntPtr callbackPointer = Marshal.GetFunctionPointerForDelegate(callback);
    private static readonly IntPtr mainQueue = MacNative.ExportedAddress(MacNative.LibSystem, "_dispatch_main_q");

    private sealed class Job
    {
        public required Action Work;
        public ExceptionDispatchInfo? Failure;
    }

    public static bool IsMainThread => MacNative.pthread_main_np() != 0;

    /// <summary>
    ///  Runs the work on the main thread and returns when it has finished.
    ///  What the work throws is thrown again here, on the calling thread.
    /// </summary>
    public static void Run(Action work)
    {
        if (IsMainThread)
        {
            work();
            return;
        }

        var job = new Job { Work = work };
        var handle = GCHandle.Alloc(job);
        try
        {
            MacNative.dispatch_sync_f(mainQueue, GCHandle.ToIntPtr(handle), callbackPointer);
        }
        finally
        {
            handle.Free();
        }
        job.Failure?.Throw();
    }

    private static void RunWork(IntPtr context)
    {
        var job = (Job)GCHandle.FromIntPtr(context).Target!;
        // An exception must not travel through the system's code back to the caller.
        try { job.Work(); }
        catch (Exception ex) { job.Failure = ExceptionDispatchInfo.Capture(ex); }
    }
}
#endif
