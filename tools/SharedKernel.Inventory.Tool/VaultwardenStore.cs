using SharedKernel.InfrastructureInventory.Sops;
using SharedKernel.InfrastructureInventory.Yaml;
using SharedKernel.Processes;
using SharedKernel.Results;
using SharedKernel.Secrets;
using SharedKernel.Secrets.Sops;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads values out of the site's encrypted store the way every protected command does: it checks the recipient policy of the site first, then decrypts one value at a time with SOPS and an age identity.</summary>
internal static class VaultwardenStore
{
    /// <summary>Checks the recipient policy of the site's encrypted files, when the invocation names the site inventory.</summary>
    /// <param name="inventoryPath">The site inventory, or <see langword="null"/>.</param>
    /// <param name="root">The directory that holds the encrypted files.</param>
    /// <param name="ct">Cancels the check.</param>
    internal static async Task<Result> VerifyRecipients(string? inventoryPath, string root, CancellationToken ct)
    {
        if (inventoryPath is null)
        {
            return Result.Ok();
        }

        var loaded = await InventoryYamlReader.ReadFile(inventoryPath, ct).ConfigureAwait(false);
        if (loaded.TryGetError(out var invalid))
        {
            return Result.Error("The site inventory is invalid, so no encrypted value was read.");
        }

        var policy = await InventorySecretVerifier.Verify(loaded.Value, root, ct).ConfigureAwait(false);
        return policy.IsFailure ? Result.Error("The encrypted files do not satisfy the site's recipient policy, so no encrypted value was read.") : Result.Ok();
    }

    /// <summary>Decrypts one value with SOPS and the age identity.</summary>
    /// <param name="root">The directory that holds the encrypted files.</param>
    /// <param name="reference">The value to read.</param>
    /// <param name="identityFile">The age identity file.</param>
    /// <param name="ct">Cancels the read.</param>
    internal static async Task<Result<SecretBytes>> Read(string root, SecretRef reference, string? identityFile, CancellationToken ct)
    {
        if (identityFile is null)
        {
            return Result.Error<SecretBytes>("Supply an age identity file.");
        }

        var identity = AgeIdentityRef.Create(identityFile);
        var sops = PathExecutableResolver.Default.Find("sops");
        if (identity.IsFailure || sops is null)
        {
            return Result.Error<SecretBytes>("Supply a usable age identity file and the SOPS executable.");
        }

        return await new ProcessSopsTool(new SystemToolRunner(), sops).DecryptValue(root, reference, identity.Value, ct).ConfigureAwait(false);
    }
}
