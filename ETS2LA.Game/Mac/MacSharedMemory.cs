#if MACOS
using System.Runtime.InteropServices;

namespace ETS2LA.Game.Mac;

/// <summary>
///  A POSIX shared memory object created by one of the game plugins.
///  macOS has no /dev/shm, and .NET's MemoryMappedFile refuses shared memory
///  descriptors, so we map the memory ourselves. The read and write calls
///  come from UnmanagedMemoryAccessor and match MemoryMappedViewAccessor,
///  which the other platforms use.
/// </summary>
public sealed class MacSharedMemory : UnmanagedMemoryAccessor
{
    private const int O_RDONLY = 0x0000;
    private const int O_RDWR = 0x0002;
    private const int PROT_READ = 0x01;
    private const int PROT_WRITE = 0x02;
    private const int MAP_SHARED = 0x0001;
    private const int ENOENT = 2;

    // struct stat on Darwin (64-bit inodes) is 144 bytes, st_size sits at offset 96.
    private const int StatSize = 144;
    private const int StatSizeOffset = 96;

    private static readonly IntPtr MAP_FAILED = new IntPtr(-1);

    // shm_open is variadic in C. We only ever open existing objects, where the
    // mode argument is ignored, so the variadic calling convention on arm64
    // doesn't matter. Don't add a create path here.
    [DllImport("libSystem.dylib", EntryPoint = "shm_open", SetLastError = true)]
    private static extern int ShmOpen([MarshalAs(UnmanagedType.LPStr)] string name, int oflag, int mode);

    [DllImport("libSystem.dylib", EntryPoint = "mmap", SetLastError = true)]
    private static extern IntPtr Mmap(IntPtr address, nuint length, int protection, int flags, int fd, long offset);

    [DllImport("libSystem.dylib", EntryPoint = "munmap", SetLastError = true)]
    private static extern int Munmap(IntPtr address, nuint length);

    [DllImport("libSystem.dylib", EntryPoint = "close", SetLastError = true)]
    private static extern int Close(int fd);

    [DllImport("libSystem.dylib", EntryPoint = "fstat", SetLastError = true)]
    private static extern int FStatArm64(int fd, [Out] byte[] buffer);

    // On x86_64 the plain fstat symbol is the legacy variant with a different layout.
    [DllImport("libSystem.dylib", EntryPoint = "fstat$INODE64", SetLastError = true)]
    private static extern int FStatX64(int fd, [Out] byte[] buffer);

    private sealed class MappedRegion : SafeBuffer
    {
        private readonly nuint _length;

        public MappedRegion(IntPtr address, nuint length) : base(ownsHandle: true)
        {
            _length = length;
            SetHandle(address);
            Initialize(length);
        }

        protected override bool ReleaseHandle()
        {
            return Munmap(handle, _length) == 0;
        }
    }

    private readonly MappedRegion _region;

    private MacSharedMemory(MappedRegion region, int size, FileAccess access)
        : base(region, 0, size, access)
    {
        _region = region;
    }

    /// <summary>
    ///  Opens a shared memory object that already exists. This never creates one,
    ///  that's the job of the game plugin.
    /// </summary>
    /// <param name="name">Name of the object, with a leading slash. For example "/SCSTelemetry".</param>
    /// <param name="size">How many bytes to map.</param>
    /// <param name="writable">Whether the memory should also be writable.</param>
    /// <exception cref="FileNotFoundException">No object with that name exists, the game is probably not running.</exception>
    /// <exception cref="IOException">The object couldn't be mapped, or it's smaller than <paramref name="size"/>.</exception>
    public static MacSharedMemory OpenExisting(string name, int size, bool writable)
    {
        int fd = ShmOpen(name, writable ? O_RDWR : O_RDONLY, 0);
        if (fd < 0)
        {
            int error = Marshal.GetLastPInvokeError();
            if (error == ENOENT)
                throw new FileNotFoundException($"Shared memory '{name}' does not exist.");
            throw new IOException($"Could not open shared memory '{name}' (errno {error}).");
        }

        try
        {
            // Reading past the end of a mapping kills the process with a bus error,
            // so make sure the object is at least as large as what we're about to map.
            long actualSize = GetSize(fd, name);
            if (actualSize < size)
                throw new IOException($"Shared memory '{name}' is {actualSize} bytes, expected at least {size}.");

            int protection = writable ? PROT_READ | PROT_WRITE : PROT_READ;
            IntPtr address = Mmap(IntPtr.Zero, (nuint)size, protection, MAP_SHARED, fd, 0);
            if (address == MAP_FAILED)
                throw new IOException($"Could not map shared memory '{name}' (errno {Marshal.GetLastPInvokeError()}).");

            var region = new MappedRegion(address, (nuint)size);
            return new MacSharedMemory(region, size, writable ? FileAccess.ReadWrite : FileAccess.Read);
        }
        finally
        {
            // The mapping stays valid after the descriptor is closed.
            Close(fd);
        }
    }

    private static long GetSize(int fd, string name)
    {
        byte[] stat = new byte[StatSize];
        int result = RuntimeInformation.ProcessArchitecture == Architecture.X64
            ? FStatX64(fd, stat)
            : FStatArm64(fd, stat);

        if (result != 0)
            throw new IOException($"Could not read the size of shared memory '{name}' (errno {Marshal.GetLastPInvokeError()}).");

        return BitConverter.ToInt64(stat, StatSizeOffset);
    }

    /// <summary>
    ///  Shared memory has nothing to flush. This only exists so calling code
    ///  looks the same as with a MemoryMappedViewAccessor.
    /// </summary>
    public void Flush() { }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
            _region.Dispose();
    }
}
#endif
