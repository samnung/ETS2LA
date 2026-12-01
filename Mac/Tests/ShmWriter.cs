namespace ETS2LA.Mac.Tests;

/// <summary>
///  Runs the x86_64 shm_writer helper, which stands in for a game plugin:
///  it creates a shared-memory object and reports what it reads from it.
/// </summary>
public sealed class ShmWriter : HelperProcess
{
    public ShmWriter(string name, int size, int probeOffset = 4)
        : base(HelperPath(), $"{name} {size} {probeOffset}", "ready")
    {
        Start();
    }

    /// <summary>A name that is unique per test and under macOS' 31 character limit.</summary>
    public static string UniqueName() => "/ETS2LAT_" + Guid.NewGuid().ToString("N")[..8];

    private static string HelperPath()
    {
        string? fromEnvironment = Environment.GetEnvironmentVariable("SHM_WRITER");
        if (!string.IsNullOrEmpty(fromEnvironment))
            return fromEnvironment;

        return FindInRepo("Mac", "Tests", "native", "shm_writer")
            ?? throw new FileNotFoundException("shm_writer is not built. Run Mac/test.sh, which builds it.");
    }
}
