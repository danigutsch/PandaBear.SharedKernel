using System.Security.Cryptography;
using System.Text;
using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Sops;
using SharedKernel.InfrastructureInventory.Yaml;
using SharedKernel.IO;
using SharedKernel.Results;
using SharedKernel.Secrets;

namespace SharedKernel.Inventory.Tool;

/// <summary>One reviewed Compose snapshot and the verified encrypted files used by its declared services.</summary>
internal sealed class ServiceInputs : IDisposable
{
    private readonly DirectoryInfo snapshot;

    /// <summary>Retains the verified immutable inputs for the duration of a command.</summary>
    internal ServiceInputs(DirectoryInfo snapshot, byte[] compose, string digest, IReadOnlyDictionary<string, string> images, string credentials, IReadOnlyDictionary<string, byte[]>? assets = null)
    {
        this.snapshot = snapshot;
        Compose = compose;
        Digest = digest;
        Images = images;
        Credentials = credentials;
        Assets = assets ?? new Dictionary<string, byte[]>(StringComparer.Ordinal);
    }

    /// <summary>Approved public bytes used for the native invocation.</summary>
    internal byte[] Compose { get; }

    /// <summary>Verified companion files relative to the native Compose project.</summary>
    internal IReadOnlyDictionary<string, byte[]> Assets { get; }

    /// <summary>SHA-256 of the approved artifact.</summary>
    internal string Digest { get; }

    /// <summary>Digest-pinned service image references.</summary>
    internal IReadOnlyDictionary<string, string> Images { get; }

    /// <summary>Hash over encrypted input provenance and its service selectors.</summary>
    internal string Credentials { get; }

    /// <summary>Directory containing the checked encrypted snapshots.</summary>
    internal string SecretRoot => snapshot.FullName;

    /// <summary>Reads the exact reviewed artifact and prepares encrypted snapshots before contacting a guest.</summary>
    internal static async Task<Result<ServiceInputs>> Read(InfrastructureInventory.Inventory site, string hostId, string siteRoot, string path, string digest, CancellationToken token)
    {
        if (digest is not { Length: 64 } || !digest.All(char.IsAsciiHexDigit) || !RepositoryPath.TryParse(path, out var relative))
        {
            return Result.Error<ServiceInputs>("Supply a site-relative Compose path and the reviewed SHA-256 digest.");
        }

        DirectoryInfo? temporary = null;
        try
        {
            var bytes = await BoundedReader.ReadFile(relative.ResolveUnder(siteRoot), 1_048_576, token).ConfigureAwait(false);
            var actual = bytes is null ? null : Convert.ToHexStringLower(SHA256.HashData(bytes));
            if (bytes is null || actual is null || !actual.Equals(digest, StringComparison.OrdinalIgnoreCase))
            {
                return Result.Error<ServiceInputs>("The Compose artifact does not match the reviewed SHA-256 digest.");
            }

            var inspected = InventoryComposeInspector.Images(site, hostId, new UTF8Encoding(false, true).GetString(bytes));
            if (inspected.TryGetError(out var invalid))
            {
                return Result<ServiceInputs>.FromError(invalid);
            }

            Dictionary<string, byte[]> assets = new(StringComparer.Ordinal);
            foreach (var service in site.Services.OfType<VictoriaMetricsService>().Where(service => service.Host == hostId && service.Scrape is not null))
            {
                var files = await MetricsScrapeFiles.Read(siteRoot, service.Scrape!, token).ConfigureAwait(false);
                if (files.TryGetError(out var invalidFiles))
                {
                    return Result<ServiceInputs>.FromError(invalidFiles);
                }

                var directory = MetricsScrapeFiles.PublishedDirectory(service.Scrape!);
                foreach (var (target, contents) in files.Value)
                {
                    assets[directory + "/" + MetricsScrapeFiles.PublishedFile(target)] = Encoding.UTF8.GetBytes(contents);
                }
            }

            temporary = Directory.CreateTempSubdirectory("inventory-services-");
            Dictionary<string, string> cipherHashes = new(StringComparer.Ordinal);
            foreach (var secret in site.Secrets)
            {
                var file = EncryptedFilePath.Create(secret.Path).Value;
                var source = file.ResolveUnder(siteRoot);
                if (source.IsFailure)
                {
                    return Result.Error<ServiceInputs>("An encrypted file is outside the site checkout.");
                }

                var cipher = await BoundedReader.ReadFile(source.Value, 16 * 1024 * 1024, token).ConfigureAwait(false);
                if (cipher is null)
                {
                    return Result.Error<ServiceInputs>("An encrypted file exceeds the supported size.");
                }

                var destination = RepositoryPath.Parse(secret.Path).ResolveUnder(temporary.FullName);
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                await File.WriteAllBytesAsync(destination, cipher, token).ConfigureAwait(false);
                cipherHashes.Add(secret.Path, Convert.ToHexStringLower(SHA256.HashData(cipher)));
            }

            var recipients = await InventorySecretVerifier.Verify(site, temporary.FullName, token).ConfigureAwait(false);
            if (recipients.TryGetError(out var policy))
            {
                return Result<ServiceInputs>.FromError(policy);
            }

            var references = site.Services.Where(service => service.Host == hostId).OrderBy(static service => service.Id, StringComparer.Ordinal)
                .SelectMany(service => service.Credentials.OrderBy(binding => binding.Parameter, StringComparer.Ordinal)
                    .Select(binding => service.Id + "\t" + binding.Secret + "\t" + cipherHashes[SecretRef.Create(binding.Secret).Value.File.Value]));
            var fingerprint = string.Join('\n', references);
            var content = new ServiceInputs(temporary, bytes, actual, inspected.Value, Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(fingerprint))), assets);
            temporary = null;
            return Result.Ok(content);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            return Result.Error<ServiceInputs>("Cannot read the approved Compose artifact or encrypted site file.");
        }
        finally
        {
            temporary?.Delete(true);
        }
    }

    /// <inheritdoc />
    public void Dispose() => snapshot.Delete(true);
}
