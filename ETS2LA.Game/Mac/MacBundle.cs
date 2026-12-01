#if MACOS
using System.Diagnostics;

namespace ETS2LA.Game.Mac;

/// <summary>
///  ETS2LA on macOS runs either as an installed app (ETS2LA.app) or straight
///  from the build folder during development.
/// </summary>
public static class MacBundle
{
    /// <summary>
    ///  The app bundle the given executable is the main program of,
    ///  or null when it is not inside one.
    /// </summary>
    public static string? PathFromExecutable(string? executablePath)
    {
        if (string.IsNullOrEmpty(executablePath))
            return null;

        // <something>.app/Contents/MacOS/<executable>
        string? macOS = Path.GetDirectoryName(executablePath);
        string? contents = Path.GetDirectoryName(macOS);
        string? bundle = Path.GetDirectoryName(contents);
        if (bundle == null ||
            Path.GetFileName(macOS) != "MacOS" ||
            Path.GetFileName(contents) != "Contents" ||
            !bundle.EndsWith(".app", StringComparison.OrdinalIgnoreCase))
            return null;

        return bundle;
    }

    /// <summary>
    ///  How to start ETS2LA again. The new instance waits for the given process to end.
    ///  The installed app is reopened as an app, so macOS still treats it as ETS2LA:
    ///  same Dock icon, same permissions. A build folder executable is started directly.
    /// </summary>
    public static ProcessStartInfo RestartCommand(string executablePath, int parentProcessId)
    {
        string handOver = $"--restart-parent-process-id={parentProcessId}";
        string? bundle = PathFromExecutable(executablePath);

        ProcessStartInfo info;
        if (bundle != null)
        {
            info = new ProcessStartInfo { FileName = "/usr/bin/open", UseShellExecute = false };
            info.ArgumentList.Add("-n");
            info.ArgumentList.Add(bundle);
            info.ArgumentList.Add("--args");
        }
        else
        {
            info = new ProcessStartInfo { FileName = executablePath, UseShellExecute = true };
        }
        info.ArgumentList.Add(handOver);
        return info;
    }
}
#endif
