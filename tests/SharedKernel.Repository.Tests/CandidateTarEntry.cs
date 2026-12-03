using System.Formats.Tar;

namespace SharedKernel.Repository.Tests;

/// <summary>What one entry of a tar archive records, with its content read into memory.</summary>
/// <param name="Name">The entry name.</param>
/// <param name="Type">The entry type.</param>
/// <param name="Mode">The permission bits.</param>
/// <param name="Uid">The owner user id.</param>
/// <param name="Gid">The owner group id.</param>
/// <param name="ModificationTime">The recorded modification time.</param>
/// <param name="Content">The entry bytes.</param>
internal sealed record CandidateTarEntry(
    string Name, TarEntryType Type, UnixFileMode Mode, int Uid, int Gid, DateTimeOffset ModificationTime, byte[] Content);
