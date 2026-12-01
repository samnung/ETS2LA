using ETS2LA.Game.Mac;

namespace ETS2LA.Mac.Tests;

public class MacSharedMemoryTests : IDisposable
{
    private readonly string Name = ShmWriter.UniqueName();
    private readonly ShmWriter _writer;

    public MacSharedMemoryTests()
    {
        _writer = new ShmWriter(Name, 128);
    }

    public void Dispose() => _writer.Dispose();

    [Fact]
    public void OpenExisting_missing_name_throws_FileNotFoundException() =>
        Assert.Throws<FileNotFoundException>(() => MacSharedMemory.OpenExisting("/ETS2LATestMissing", 128, false));

    [Fact]
    public void Reads_values_written_by_an_x86_64_process()
    {
        using var memory = MacSharedMemory.OpenExisting(Name, 128, false);
        var buffer = new byte[128];
        memory.ReadArray(0, buffer, 0, 128);

        Assert.Equal(42.5f, BitConverter.ToSingle(buffer, 0));
        Assert.Equal(-1.25f, BitConverter.ToSingle(buffer, 124));
    }

    [Fact]
    public void Writes_are_seen_by_the_x86_64_process()
    {
        using var memory = MacSharedMemory.OpenExisting(Name, 128, true);
        memory.Write(4, 0.75f);
        memory.Write(8, true);
        memory.Flush();

        Assert.Contains("in=0.750000 flag=1", _writer.WaitForLine(line => line.StartsWith("in=0.75")));
    }

    [Fact]
    public void OpenExisting_larger_than_object_throws_IOException() =>
        Assert.Throws<IOException>(() => MacSharedMemory.OpenExisting(Name, 65536, false));

    [Fact]
    public void Reopen_after_the_writer_is_killed_and_restarted_reads_the_new_object()
    {
        using (var memory = MacSharedMemory.OpenExisting(Name, 128, true))
            memory.Write(4, 0.75f);

        _writer.KillHard(); // leaves the object behind, like a crashed game
        _writer.Start();    // replaces it

        using var again = MacSharedMemory.OpenExisting(Name, 128, false);
        var buffer = new byte[128];
        again.ReadArray(0, buffer, 0, 128);

        Assert.Equal(42.5f, BitConverter.ToSingle(buffer, 0));
        Assert.Equal(0f, BitConverter.ToSingle(buffer, 4));
    }

    [Fact]
    public void Write_after_dispose_throws_ObjectDisposedException()
    {
        var memory = MacSharedMemory.OpenExisting(Name, 128, true);
        memory.Dispose();

        Assert.Throws<ObjectDisposedException>(() => memory.Write(4, 1f));
    }
}
