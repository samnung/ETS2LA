using ETS2LA.Game.Mac;

namespace ETS2LA.Mac.Tests;

/// <summary>
///  ETS2LA runs either as the installed app or straight from the build folder.
///  Restarting has to bring back whichever it was.
/// </summary>
public class MacBundleTests
{
    [Theory]
    [InlineData("/Applications/ETS2LA.app/Contents/MacOS/ETS2LA", "/Applications/ETS2LA.app")]
    [InlineData("/Users/x/My Apps/ETS2LA.app/Contents/MacOS/ETS2LA", "/Users/x/My Apps/ETS2LA.app")]
    [InlineData("/repo/ETS2LA/bin/Debug/net10.0/ETS2LA", null)]
    [InlineData("/a/b.app/Contents/MacOS/sub/ETS2LA", null)]
    [InlineData(null, null)]
    public void Bundle_path_comes_from_the_executable_path(string? executable, string? expected) =>
        Assert.Equal(expected, MacBundle.PathFromExecutable(executable));

    [Fact]
    public void A_bundled_app_restarts_by_reopening_the_bundle_as_a_new_instance()
    {
        var info = MacBundle.RestartCommand("/Applications/ETS2LA.app/Contents/MacOS/ETS2LA", 42);

        Assert.Equal("/usr/bin/open", info.FileName);
        Assert.Equal(new[] { "-n", "/Applications/ETS2LA.app", "--args", "--restart-parent-process-id=42" }, info.ArgumentList);
        Assert.False(info.UseShellExecute);
    }

    [Fact]
    public void An_unbundled_build_restarts_the_executable_as_before()
    {
        var info = MacBundle.RestartCommand("/repo/ETS2LA/bin/Debug/net10.0/ETS2LA", 42);

        Assert.Equal("/repo/ETS2LA/bin/Debug/net10.0/ETS2LA", info.FileName);
        Assert.Equal(new[] { "--restart-parent-process-id=42" }, info.ArgumentList);
        Assert.True(info.UseShellExecute);
    }
}
