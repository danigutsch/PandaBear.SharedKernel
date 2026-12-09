using System.Runtime.InteropServices;

namespace SharedKernel.IO;

/// <summary>The fields read from the Linux statx ABI when verifying a held file or directory.</summary>
[StructLayout(LayoutKind.Explicit, Size = 256)]
internal readonly struct LinuxFileStatus
{
    /// <summary>Fields the filesystem supplied.</summary>
    [FieldOffset(0)] internal readonly uint Mask;
    /// <summary>Number of names linked to this inode.</summary>
    [FieldOffset(16)] internal readonly uint Links;
    /// <summary>Numeric owner of the file.</summary>
    [FieldOffset(20)] internal readonly uint Owner;
    /// <summary>File type and permission bits.</summary>
    [FieldOffset(28)] internal readonly ushort Mode;
    /// <summary>Inode number within the device.</summary>
    [FieldOffset(32)] internal readonly ulong Inode;
    [FieldOffset(136)] private readonly uint deviceMajor;
    [FieldOffset(140)] private readonly uint deviceMinor;

    /// <summary>Combined major and minor device numbers.</summary>
    internal ulong Device => ((ulong)deviceMajor << 32) | deviceMinor;
}
