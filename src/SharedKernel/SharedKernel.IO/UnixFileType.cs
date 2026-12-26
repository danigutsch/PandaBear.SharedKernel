namespace SharedKernel.IO;

/// <summary>What a Unix filesystem entry is.</summary>
public enum UnixFileType
{
    /// <summary>The filesystem reported a type that this enumeration does not name.</summary>
    Unknown = 0,

    /// <summary>A regular file.</summary>
    RegularFile = 1,

    /// <summary>A directory.</summary>
    Directory = 2,

    /// <summary>A symbolic link.</summary>
    SymbolicLink = 3,

    /// <summary>A named pipe (FIFO).</summary>
    NamedPipe = 4,

    /// <summary>A socket.</summary>
    Socket = 5,

    /// <summary>A character device.</summary>
    CharacterDevice = 6,

    /// <summary>A block device.</summary>
    BlockDevice = 7,
}
