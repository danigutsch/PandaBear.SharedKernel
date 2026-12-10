namespace SharedKernel.Inventory.Tool;

/// <summary>What the server's checksum check says about one file.</summary>
internal enum ImmichUploadVerdict
{
    /// <summary>The server does not hold these bytes for this user.</summary>
    Absent,

    /// <summary>The server holds these bytes for this user and they are not in its trash.</summary>
    Present,

    /// <summary>The server holds these bytes only in its trash, which a purge empties.</summary>
    Trashed
}
