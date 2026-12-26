namespace SharedKernel.Workstation;

/// <summary>Which permissions a file of the home directory has on Unix.</summary>
internal enum HomeFileAccess
{
    /// <summary>Others can read it, and nobody else can write it. An executable one can be run.</summary>
    Readable,

    /// <summary>Only the owner can read and write it.</summary>
    OwnerOnly,

    /// <summary>It keeps the permissions of the replaced file, without those of others to write.</summary>
    Kept,
}
