using System.Security.Cryptography;
using System.Text;
using SharedKernel.InfrastructureInventory.Sops;
using SharedKernel.IO;
using SharedKernel.Results;
using SharedKernel.Secrets;

namespace SharedKernel.Inventory.Tool;

/// <summary>Copies the encrypted files once and verifies their recipients before the service planner uses their provenance.</summary>
internal static class ServiceCredentialSnapshot
{
    /// <summary>Returns the selected credential fingerprint for a checked, controller-owned snapshot.</summary>
    internal static async Task<Result<string>> Capture(InfrastructureInventory.Inventory site, string hostId, string siteRoot, string destinationRoot, CancellationToken token)
    {
        Dictionary<string, string> cipherHashes = new(StringComparer.Ordinal);
        foreach (var secret in site.Secrets)
        {
            var file = EncryptedFilePath.Create(secret.Path).Value;
            var source = file.ResolveUnder(siteRoot);
            if (source.IsFailure)
            {
                return Result.Error<string>("An encrypted file is outside the site checkout.");
            }

            var cipher = await BoundedReader.ReadFile(source.Value, 16 * 1024 * 1024, token).ConfigureAwait(false);
            if (cipher is null)
            {
                return Result.Error<string>("An encrypted file exceeds the supported size.");
            }

            var destination = RepositoryPath.Parse(secret.Path).ResolveUnder(destinationRoot);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            await File.WriteAllBytesAsync(destination, cipher, token).ConfigureAwait(false);
            cipherHashes.Add(secret.Path, Convert.ToHexStringLower(SHA256.HashData(cipher)));
        }

        var recipients = await InventorySecretVerifier.Verify(site, destinationRoot, token).ConfigureAwait(false);
        if (recipients.TryGetError(out var policy))
        {
            return Result<string>.FromError(policy);
        }

        var references = site.Services.Where(service => service.Host == hostId).OrderBy(static service => service.Id, StringComparer.Ordinal)
            .SelectMany(service => service.Credentials.OrderBy(binding => binding.Parameter, StringComparer.Ordinal)
                .Select(binding => service.Id + "\t" + binding.Secret + "\t" + cipherHashes[SecretRef.Create(binding.Secret).Value.File.Value]));
        var fingerprint = string.Join('\n', references);
        return Result.Ok(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(fingerprint))));
    }
}
