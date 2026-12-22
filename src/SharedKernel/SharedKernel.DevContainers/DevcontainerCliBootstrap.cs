using System.IO.Compression;
using System.Security.Cryptography;
using SharedKernel.IO;

namespace SharedKernel.DevContainers;

/// <summary>
/// Downloads the pinned Node.js runtime and Dev Container CLI package, verifies their hashes before reading them,
/// and extracts only <c>bin/node</c> and the CLI package into a cache directory.
/// </summary>
internal static class DevcontainerCliBootstrap
{
    private const int MaxArchiveBytes = 256 * 1024 * 1024;
    private const long MaxExpandedBytes = 1024L * 1024 * 1024;
    private const int MaxPackageEntries = 100_000;
    private const string IntegrityPrefix = "sha512-";
    private const UnixFileMode ExecutableMode =
        UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
        | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute;

    /// <summary>
    /// Returns the cached CLI under <paramref name="toolsDirectory"/>, downloading and extracting it first when the
    /// cache for <paramref name="pins"/> does not exist.
    /// </summary>
    /// <exception cref="InvalidOperationException">A download fails, a hash does not match, or an archive is unsafe or incomplete.</exception>
    public static async Task<DevcontainerCli> Ensure(string toolsDirectory, DevcontainerCliPins pins, HttpClient httpClient, CancellationToken ct)
    {
        var prefix = Path.Combine(toolsDirectory, $"devcontainers-cli-{pins.CliVersion}-node-{pins.NodeVersion}");
        DevcontainerCli cli = new(
            Path.Combine(prefix, "node", "v" + pins.NodeVersion, "bin", "node"),
            Path.Combine(prefix, "cli", pins.CliVersion, "package", "devcontainer.js"));

        // WHY: The cache directory appears only through the move below, so an existing one is complete.
        if (Directory.Exists(prefix))
        {
            return cli;
        }

        string? staging = null;
        try
        {
            var nodeArchive = await Download(
                httpClient, pins.NodeArchive, HashAlgorithmName.SHA256, Convert.FromHexString(pins.NodeSha256), "Node.js archive", "SHA-256", ct).ConfigureAwait(false);

            // WHY: An integrity value in another format has no digest to compare, so it matches nothing.
            var cliDigest = pins.CliIntegrity.StartsWith(IntegrityPrefix, StringComparison.Ordinal)
                ? Convert.FromBase64String(pins.CliIntegrity[IntegrityPrefix.Length..])
                : [];
            var cliArchive = await Download(
                httpClient, pins.CliArchive, HashAlgorithmName.SHA512, cliDigest, "Dev Container CLI archive", "npm integrity", ct).ConfigureAwait(false);

            Directory.CreateDirectory(toolsDirectory);
            staging = Path.Combine(toolsDirectory, ".staging-" + Guid.NewGuid().ToString("N"));
            await ExtractNode(
                nodeArchive,
                $"node-v{pins.NodeVersion}-linux-x64/bin/node",
                Path.Combine(staging, Path.GetRelativePath(prefix, cli.Executable)),
                ct).ConfigureAwait(false);
            var cliRoot = Path.Combine(staging, "cli", pins.CliVersion);
            await ExtractPackage(cliArchive, cliRoot, ct).ConfigureAwait(false);
            if (!File.Exists(Path.Combine(cliRoot, "package", "devcontainer.js")))
            {
                throw new InvalidOperationException("Dev Container CLI archive has no package/devcontainer.js.");
            }

            try
            {
                Directory.Move(staging, prefix);
                staging = null;
            }
            catch (IOException) when (Directory.Exists(prefix))
            {
                // A concurrent run published the same pins first; its cache is equivalent.
            }

            return cli;
        }
        finally
        {
            if (staging is not null && Directory.Exists(staging))
            {
                Directory.Delete(staging, recursive: true);
            }
        }
    }

    private static async Task<byte[]> Download(
        HttpClient httpClient, Uri uri, HashAlgorithmName algorithm, byte[] digest, string archive, string pin, CancellationToken ct)
    {
        try
        {
            return await PinnedDownload.Read(httpClient, uri, algorithm, digest, MaxArchiveBytes, ct).ConfigureAwait(false);
        }
        catch (HttpRequestException exception) when (exception.StatusCode is { } status)
        {
            throw new InvalidOperationException($"Downloading {uri} failed with HTTP status {(int)status}.");
        }
        catch (HttpRequestException exception)
        {
            // WHY: The transport message can carry request details, so it is not echoed.
            throw new InvalidOperationException($"Downloading {uri} failed.", exception);
        }
        catch (InvalidDataException exception)
        {
            throw new InvalidOperationException($"{archive} {uri} was not accepted against its pinned {pin}. {exception.Message}", exception);
        }
    }

    private static async Task ExtractNode(byte[] archive, string entryName, string destination, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        try
        {
            var node = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            await using (node.ConfigureAwait(false))
            {
                using var compressed = new MemoryStream(archive, writable: false);
                var tar = new GZipStream(compressed, CompressionMode.Decompress);
                await using (tar.ConfigureAwait(false))
                {
                    await TarContent.CopyFile(tar, entryName, node, MaxExpandedBytes, ct).ConfigureAwait(false);
                }
            }
        }
        catch (InvalidDataException exception)
        {
            throw new InvalidOperationException($"Node.js archive was rejected. {exception.Message}", exception);
        }

        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(destination, ExecutableMode);
        }
    }

    // Extraction writes only below package/: every segment is a plain name, so no entry can leave the cache directory.
    private static async Task ExtractPackage(byte[] archive, string root, CancellationToken ct)
    {
        try
        {
            using var compressed = new MemoryStream(archive, writable: false);
            var tar = new GZipStream(compressed, CompressionMode.Decompress);
            await using (tar.ConfigureAwait(false))
            {
                await TarContent.Extract(tar, root, new TarExtraction(MaxExpandedBytes, MaxPackageEntries) { Root = "package" }, ct).ConfigureAwait(false);
            }
        }
        catch (InvalidDataException exception)
        {
            throw new InvalidOperationException($"Dev Container CLI archive was rejected. {exception.Message}", exception);
        }
    }
}
