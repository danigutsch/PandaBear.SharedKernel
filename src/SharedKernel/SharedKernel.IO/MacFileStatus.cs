using System.Buffers.Binary;
using System.Runtime.Versioning;

namespace SharedKernel.IO;

/// <summary>Reads the fields of the macOS <c>struct stat</c> with 64-bit inodes, the layout of arm64 and of the <c>$INODE64</c> functions on x64.</summary>
[UnsupportedOSPlatform("windows")]
internal static class MacFileStatus
{
    /// <summary>The bytes to reserve for the structure: it has 144, and the rest is headroom.</summary>
    public const int Size = 256;

    private const int Device = 0;
    private const int Mode = 4;
    private const int LinkCount = 6;
    private const int Inode = 8;
    private const int Owner = 16;
    private const int ChangeSeconds = 64;
    private const int ChangeNanoseconds = 72;

    /// <summary>Describes the entry whose structure the operating system wrote to <paramref name="status"/>. Both architectures are little-endian.</summary>
    public static UnixFileStatus Describe(ReadOnlySpan<byte> status) => new(
        BinaryPrimitives.ReadUInt16LittleEndian(status[Mode..]),
        BinaryPrimitives.ReadUInt32LittleEndian(status[Owner..]),
        BinaryPrimitives.ReadUInt16LittleEndian(status[LinkCount..]),
        BinaryPrimitives.ReadUInt32LittleEndian(status[Device..]),
        BinaryPrimitives.ReadUInt64LittleEndian(status[Inode..]))
    {
        ChangeTime = UnixStat.Time(BinaryPrimitives.ReadInt64LittleEndian(status[ChangeSeconds..]), BinaryPrimitives.ReadInt64LittleEndian(status[ChangeNanoseconds..])),
    };
}
