namespace ETS2LA.Mac.Tests;

/// <summary>
///  Runs the real controller plugin inside Mac/plugins' stand-in host, polling
///  its input device like the game does. Only available after
///  Mac/plugins/build.sh has been run.
/// </summary>
public sealed class PluginHost : HelperProcess
{
    private PluginHost(string host, string dylib)
        : base(host, $"input \"{dylib}\" --poll", "init=0")
    {
        Start();
    }

    /// <summary>Starts the host with the controller plugin, or returns null if they are not built.</summary>
    public static PluginHost? StartControllerOrNull()
    {
        string? host = Environment.GetEnvironmentVariable("SCS_HOST");
        if (string.IsNullOrEmpty(host))
            host = FindInRepo("Mac", "plugins", ".build", "host");

        string? dylib = Environment.GetEnvironmentVariable("SCS_CONTROLLER_DYLIB");
        if (string.IsNullOrEmpty(dylib))
            dylib = FindInRepo("Mac", "plugins", ".build", "scs-sdk-controller", "libscs_sdk_controller.dylib");

        if (host == null || dylib == null || !File.Exists(host) || !File.Exists(dylib))
            return null;

        return new PluginHost(host, dylib);
    }
}
