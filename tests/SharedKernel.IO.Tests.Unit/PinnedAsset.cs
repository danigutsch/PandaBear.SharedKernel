namespace SharedKernel.IO.Tests.Unit;

/// <summary>One entry of a consumer manifest in the installation tests: where the asset comes from, where it goes and its pins.</summary>
/// <param name="Target">The installed path relative to the home directory.</param>
/// <param name="Url">The release address.</param>
/// <param name="Sha256">The pin of the downloaded bytes.</param>
/// <param name="InstalledSha256">The pin of the installed executable or of the installed tree.</param>
/// <param name="Member">The archive member that is the executable, or <see langword="null"/> when the download is the executable or a whole tree.</param>
/// <param name="StripComponents">The leading path segments removed from a tree, or <see langword="null"/> for an executable.</param>
internal sealed record PinnedAsset(string Target, Uri Url, string Sha256, string InstalledSha256, string? Member = null, int? StripComponents = null);
