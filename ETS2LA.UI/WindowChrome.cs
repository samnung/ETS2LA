namespace ETS2LA.UI;

/// <summary>
///  Who draws the window frame. ETS2LA normally draws its own (title strip,
///  minimise / maximise / close buttons, resize edges). On macOS the system
///  draws it, so the window behaves like every other Mac window.
/// </summary>
public static class WindowChrome
{
#if MACOS
    public const bool UsesSystemFrame = true;
#else
    public const bool UsesSystemFrame = false;
#endif
}
