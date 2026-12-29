using System.Runtime.InteropServices;

namespace SharedKernel.IO;

/// <summary>The fields read from the Linux statx ABI when verifying a held file or directory.</summary>
[StructLayout(LayoutKind.Explicit, Size = 256)]
internal readonly struct LinuxFileStatus
{
    /// <summary>Fields the filesystem supplied.</summary>
    [FieldOffset(0)] public readonly uint Mask;
    /// <summary>Number of names linked to this inode.</summary>
    [FieldOffset(16)] public readonly uint Links;
    /// <summary>Numeric owner of the file.</summary>
    [FieldOffset(20)] public readonly uint Owner;
    /// <summary>Numeric group of the file.</summary>
    [FieldOffset(24)] public readonly uint Group;
    /// <summary>File type and permission bits.</summary>
    [FieldOffset(28)] public readonly ushort Mode;
    /// <summary>Inode number within the device.</summary>
    [FieldOffset(32)] public readonly ulong Inode;
    /// <summary>Whole seconds of the last change of the content or the metadata since the start of 1970.</summary>
    [FieldOffset(96)] public readonly long ChangeSeconds;
    /// <summary>Nanoseconds after <see cref="ChangeSeconds"/>.</summary>
    [FieldOffset(104)] public readonly uint ChangeNanoseconds;
    [FieldOffset(136)] private readonly uint deviceMajor;
    [FieldOffset(140)] private readonly uint deviceMinor;

    /// <summary>Combined major and minor device numbers.</summary>
    public ulong Device => ((ulong)deviceMajor << 32) | deviceMinor;
}
