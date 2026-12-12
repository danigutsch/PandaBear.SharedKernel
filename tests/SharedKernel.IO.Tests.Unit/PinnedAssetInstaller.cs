using System.IO.Compression;
using System.Security.Cryptography;

namespace SharedKernel.IO.Tests.Unit;

/// <summary>
/// A consumer's plan and apply steps written only with the shared operations: the plan reads local files, and apply
/// downloads, verifies and installs what the plan lists.
/// </summary>
internal sealed class PinnedAssetInstaller(HttpClient client, string home)
{
    private const int MaxDownloadBytes = 1024 * 1024;
    private const UnixFileMode ExecutableMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    /// <summary>Lists the assets whose installed state differs from the manifest, without any request.</summary>
    public async Task<IReadOnlyList<PinnedAsset>> Plan(IEnumerable<PinnedAsset> manifest, CancellationToken ct)
    {
        List<PinnedAsset> pending = [];
        foreach (var asset in manifest)
        {
            var path = RepositoryPath.Parse(asset.Target).ResolveUnder(home);
            var installed = asset.StripComponents is null
                ? await InstalledExecutable.Matches(path, asset.InstalledSha256, ct)
                : await FileTree.Matches(path, asset.InstalledSha256, ct);
            if (!installed)
            {
                pending.Add(asset);
            }
        }

        return pending;
    }

    /// <summary>Installs every asset the plan lists and returns how many it installed.</summary>
    public async Task<int> Apply(IEnumerable<PinnedAsset> manifest, CancellationToken ct)
    {
        var pending = await Plan(manifest, ct);
        foreach (var asset in pending)
        {
            var path = RepositoryPath.Parse(asset.Target).ResolveUnder(home);
            var download = await PinnedDownload.Read(client, asset.Url, HashAlgorithmName.SHA256, Convert.FromHexString(asset.Sha256), MaxDownloadBytes, ct);
            if (asset.StripComponents is { } strip)
            {
                await InstallTree(download, path, asset.InstalledSha256, strip, ct);
            }
            else
            {
                await InstalledExecutable.Replace(path, await Executable(download, asset.Member, ct), asset.InstalledSha256, ExecutableMode, ct);
            }
        }

        return pending.Count;
    }

    private static async Task<byte[]> Executable(byte[] download, string? member, CancellationToken ct)
    {
        if (member is null)
        {
            return download;
        }

        using var compressed = new MemoryStream(download, writable: false);
        using var tar = new GZipStream(compressed, CompressionMode.Decompress);
        using var executable = new MemoryStream();
        await TarContent.CopyFile(tar, member, executable, MaxDownloadBytes, ct);
        return executable.ToArray();
    }

    private async Task InstallTree(byte[] download, string path, string treeSha256, int strip, CancellationToken ct)
    {
        var staging = Path.Combine(home, ".stage-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var compressed = new MemoryStream(download, writable: false);
            using var tar = new GZipStream(compressed, CompressionMode.Decompress);
            await TarContent.Extract(tar, staging, new TarExtraction(MaxDownloadBytes, 64) { StripComponents = strip }, ct);
            if (!await FileTree.Matches(staging, treeSha256, ct))
            {
                throw new InvalidDataException("The extracted tree does not match its pin.");
            }

            if (FileTree.Replace(staging, path) is { } previous)
            {
                Directory.Delete(previous, recursive: true);
            }
        }
        finally
        {
            if (Directory.Exists(staging))
            {
                Directory.Delete(staging, recursive: true);
            }
        }
    }
}
