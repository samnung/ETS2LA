#if MACOS
using System.Runtime.InteropServices;

namespace ETS2LA.Overlay.Mac;

/// <summary>
///  What the OpenGL bindings need to know about the context they draw into.
///  On the other platforms GLFW answers these (see Bindings.cs); on macOS the
///  overlay's own window does, and function addresses come straight from the
///  system's OpenGL framework.
/// </summary>
internal sealed class MacGLContext : HexaGen.Runtime.IGLContext
{
    private static readonly IntPtr openGL = NativeLibrary.Load(MacNative.OpenGL);

    private readonly MacOverlayWindow window;

    public MacGLContext(MacOverlayWindow window)
    {
        this.window = window;
    }

    public nint Handle => window.Context;

    public bool IsCurrent => window.IsCurrent;

    public void Dispose()
    {
    }

    public nint GetProcAddress(string procName)
        => NativeLibrary.TryGetExport(openGL, procName, out IntPtr address) ? address : 0;

    public bool TryGetProcAddress(string procName, out nint procAddress)
    {
        procAddress = GetProcAddress(procName);
        return procAddress != 0;
    }

    // macOS offers one fixed set of OpenGL functions with a core profile and
    // nothing the overlay uses is an extension there.
    public bool IsExtensionSupported(string extensionName) => false;

    public void MakeCurrent() => window.MakeCurrent();

    public void SwapBuffers() => window.SwapBuffers();

    public void SwapInterval(int interval) => window.SetSwapInterval(interval);
}
#endif
