using System.Globalization;

namespace SharedKernel.Workstation;

/// <summary>
/// One exchange of <c>authorized_keys</c>, written as the name of the staged file before the exchange. The inodes tell afterwards which side
/// of the exchange an interruption left where.
/// </summary>
/// <param name="Device">The device.</param>
/// <param name="OldInode">The inode of the replaced file.</param>
/// <param name="OldMode">The permissions of the replaced file.</param>
/// <param name="OldDigest">The digest of the replaced file.</param>
/// <param name="NewInode">The inode of the staged file.</param>
/// <param name="NewDigest">The digest of the staged file.</param>
internal sealed record KeyExchangeRecord(string Device, ulong OldInode, UnixFileMode OldMode, string OldDigest, ulong NewInode, string NewDigest)
{
    /// <summary>The start of the name of a record.</summary>
    public const string Prefix = "pending.";

    /// <summary>Gets the file name that holds the record.</summary>
    public string FileName =>
        string.Create(CultureInfo.InvariantCulture, $"{Prefix}{Device}.{OldInode:x}.{(int)OldMode:x}.{OldDigest}.{NewInode:x}.{NewDigest}");

    /// <summary>Reads a record from its file name.</summary>
    /// <returns>The record, or <see langword="null"/> when the name is not a record of the device.</returns>
    public static KeyExchangeRecord? Parse(string fileName, string device) =>
        fileName.Split('.') is ["pending", var role, var old, var mode, { Length: 64 } oldDigest, var next, { Length: 64 } newDigest]
        && role == device
        && Number(old) is { } oldInode
        && Number(mode) is { } oldMode and <= 0xFFF
        && Number(next) is { } newInode
            ? new KeyExchangeRecord(role, oldInode, (UnixFileMode)oldMode, oldDigest, newInode, newDigest)
            : null;

    /// <summary>Reports whether a file is the replaced one, unchanged.</summary>
    public bool IsOld(InstalledFile file) => file.Inode == OldInode && file.Mode == OldMode && AuthorizedKeysText.Digest(file.Content.Span) == OldDigest;

    /// <summary>Reports whether a file is the staged one, unchanged.</summary>
    public bool IsNew(InstalledFile file) =>
        file.Inode == NewInode && file.Mode == HomeFileModes.OwnerOnly && AuthorizedKeysText.Digest(file.Content.Span) == NewDigest;

    private static ulong? Number(string text) =>
        ulong.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var number) ? number : null;
}
