using System.Diagnostics;

namespace ETS2LA.Mac.Tests;

/// <summary>
///  A native helper program that plays the game's side in a test. It prints
///  "ready" style lines we wait for, and exits when its stdin is closed.
/// </summary>
public abstract class HelperProcess : IDisposable
{
    private readonly string _path;
    private readonly string _arguments;
    private readonly string _readyLine;
    private readonly List<string> _lines = new();
    private Process? _process;

    protected HelperProcess(string path, string arguments, string readyLine)
    {
        _path = path;
        _arguments = arguments;
        _readyLine = readyLine;
    }

    /// <summary>Looks for a file by walking up from the test output folder to the repo root.</summary>
    protected static string? FindInRepo(params string[] relativeParts)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null)
        {
            string candidate = Path.Combine(new[] { directory.FullName }.Concat(relativeParts).ToArray());
            if (File.Exists(candidate))
                return candidate;
            directory = directory.Parent;
        }
        return null;
    }

    public void Start()
    {
        lock (_lines) _lines.Clear();

        var process = new Process
        {
            StartInfo = new ProcessStartInfo(_path, _arguments)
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

        WaitForLine(line => line == _readyLine, fromStart: true);
    }

    /// <summary>Waits for a matching line printed after this call (or since start), and returns it.</summary>
    public string WaitForLine(Func<string, bool> matches, double timeoutSeconds = 5, bool fromStart = false)
    {
        int from = 0;
        if (!fromStart)
            lock (_lines) from = _lines.Count;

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
        throw new TimeoutException($"{Path.GetFileName(_path)} printed no matching line within {timeoutSeconds} s. Last lines: {seen}");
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
            _process.StandardInput.Close(); // asks the helper to exit and clean up
            if (!_process.WaitForExit(2000))
                _process.Kill();
        }
        catch { }
        _process.Dispose();
        _process = null;
    }
}
