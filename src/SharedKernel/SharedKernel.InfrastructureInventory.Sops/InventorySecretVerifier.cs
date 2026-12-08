using System.Globalization;
using SharedKernel.Results;
using SharedKernel.Secrets;

namespace SharedKernel.InfrastructureInventory.Sops;

/// <summary>Checks inventory secret declarations against encrypted files in a caller-controlled checkout.</summary>
public static class InventorySecretVerifier
{
    /// <summary>Verifies recipient declarations and the SOPS metadata of every referenced file.</summary>
    /// <param name="inventory">The site declarations.</param>
    /// <param name="root">Absolute root of a stable checkout containing the encrypted files.</param>
    /// <param name="cancellationToken">Cancels the verification.</param>
    /// <returns>Success or indexed errors without file content or recipient identities.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="inventory"/> or <paramref name="root"/> is null.</exception>
    /// <exception cref="OperationCanceledException">Verification was cancelled.</exception>
    public static async Task<Result> Verify(Inventory inventory, string root, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        ArgumentNullException.ThrowIfNull(root);
        cancellationToken.ThrowIfCancellationRequested();
        var validation = InventoryValidator.Validate(inventory);
        if (validation.IsFailure)
        {
            return validation;
        }

        if (!Path.IsPathFullyQualified(root))
        {
            return Result.Invalid("Supply an absolute checkout directory.", "root", "Supply an absolute checkout directory.");
        }

        var groups = inventory.RecipientGroups.ToDictionary(static group => group.Id, static group => group.ExpectedRecipients().Value, StringComparer.Ordinal);
        var errors = new ValidationErrors();
        for (var index = 0; index < inventory.Secrets.Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var secret = inventory.Secrets[index];
            var problem = await CheckFile(root, secret.Path, groups[secret.RecipientGroup], cancellationToken).ConfigureAwait(false);
            if (problem is not null)
            {
                errors.Add(string.Create(CultureInfo.InvariantCulture, $"secrets[{index}].path"), problem);
            }
        }

        return errors.HasErrors ? errors.ToResult() : Result.Ok();
    }

    private static async Task<string?> CheckFile(string root, string path, AgeRecipientSet expected, CancellationToken cancellationToken)
    {
        var file = EncryptedFilePath.Create(path).Value;
        try
        {
            if (!file.ResolveUnder(root).TryGetValue(out var resolved))
            {
                return "The encrypted file path contains a symbolic link.";
            }

            var metadata = await SopsFileReader.ReadDirectAgeRecipients(resolved, cancellationToken).ConfigureAwait(false);
            if (!metadata.TryGetValue(out var recipients))
            {
                return metadata.Status == ResultStatus.NotFound
                    ? "The referenced encrypted file is missing."
                    : "Cannot read valid SOPS recipient metadata from the file.";
            }

            return RecipientVerification.CompareRecipients(recipients, expected).IsExact
                ? null
                : "The encrypted file does not match the declared recipient policy.";
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return "Cannot access the referenced encrypted file.";
        }
    }
}
