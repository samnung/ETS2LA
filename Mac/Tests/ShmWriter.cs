using System.Diagnostics;

namespace ETS2LA.Mac.Tests;

/// <summary>
///  Runs the x86_64 shm_writer helper, which stands in for the game:
///  it creates a shared-memory object and reports what it reads from it.
/// </summary>
public sealed class ShmWriter : IDisposable
{
    private readonly string _arguments;
    private readonly List<string> _lines = new();
    private Process? _process;

    public string Name { get; }

    public ShmWriter(string name, int size, int probeOffset = 4)
    {
        Name = name;
        _arguments = $"{name} {size} {probeOffset}";
        Start();
    }

    /// <summary>A name that is unique per test and under macOS' 31 character limit.</summary>
    public static string UniqueName() => "/ETS2LAT_" + Guid.NewGuid().ToString("N")[..8];

    public static string HelperPath()
    {
        string? fromEnvironment = Environment.GetEnvironmentVariable("SHM_WRITER");
        if (!string.IsNullOrEmpty(fromEnvironment))
            return fromEnvironment;

        // Fall back to the build location inside the repo.
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null)
        {
            string candidate = Path.Combine(directory.FullName, "Mac", "Tests", "native", "shm_writer");
            if (File.Exists(candidate))
                return candidate;
            directory = directory.Parent;
        }

        throw new FileNotFoundException("shm_writer is not built. Run Mac/test.sh, which builds it.");
    }

    public void Start()
    {
        lock (_lines) _lines.Clear();

        var process = new Process
        {
            StartInfo = new ProcessStartInfo(HelperPath(), _arguments)
            {
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                UseShellExecute = false
            }
        };
        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data != null)
                lock (_lines) _lines.Add(e.Data);
        };
        process.Start();
        process.BeginOutputReadLine();
        _process = process;

        WaitForLine(line => line == "ready");
    }

    /// <summary>Waits for a line printed after this call that matches, and returns it.</summary>
    public string WaitForLine(Func<string, bool> matches, double timeoutSeconds = 5)
    {
        int from;
        lock (_lines) from = _lines.Count;
        return WaitForLineFrom(matches, timeoutSeconds, from == 0 ? 0 : from);
    }

    private string WaitForLineFrom(Func<string, bool> matches, double timeoutSeconds, int from)
    {
        var timer = Stopwatch.StartNew();
        while (timer.Elapsed.TotalSeconds < timeoutSeconds)
        {
            lock (_lines)
            {
                for (int i = from; i < _lines.Count; i++)
                    if (matches(_lines[i]))
                        return _lines[i];
            }
            Thread.Sleep(20);
        }

        string seen;
        lock (_lines) seen = string.Join(" | ", _lines.TakeLast(5));
        throw new TimeoutException($"shm_writer printed no matching line within {timeoutSeconds} s. Last lines: {seen}");
    }

    /// <summary>Kills the helper without letting it clean up, like a crashed game.</summary>
    public void KillHard()
    {
        if (_process == null) return;
        _process.Kill();
        _process.WaitForExit();
        _process.Dispose();
        _process = null;
    }

    public void Dispose()
    {
        if (_process == null) return;
        try
        {
            _process.StandardInput.Close(); // asks the helper to exit and remove its object
            if (!_process.WaitForExit(2000))
                _process.Kill();
        }
        catch { }
        _process.Dispose();
        _process = null;
    }
}
