using System.Text;
using SharedKernel.ConfigurationFiles;
using SharedKernel.IO;
using SharedKernel.Results;

namespace SharedKernel.Secrets;

/// <summary>Validates an explicit edit to the current ordered recipient policy before replacing the reviewed file.</summary>
internal static class CreationRuleEdit
{
    private static readonly UTF8Encoding PolicyEncoding = new(false, true);

    /// <summary>Reads the current policy and saves a validated replacement confirmed by the caller.</summary>
    /// <exception cref="ArgumentNullException">The review callback is null.</exception>
    internal static async Task<Result> Run(string root, Func<string, string?> review, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(review);
        cancellationToken.ThrowIfCancellationRequested();
        var path = RepositoryPath.Parse(SecretsConfigurationFile.RelativePath);
        try
        {
            using var selected = new ReviewedFile(root, path);
            var original = await selected.Read(JsonConfigurationFile.MaxBytes, cancellationToken).ConfigureAwait(false);
            _ = SecretsConfigurationFile.Parse(original);
            int prefix = original.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? Encoding.UTF8.Preamble.Length : 0;
            string current = PolicyEncoding.GetString(original.AsSpan(prefix));
            cancellationToken.ThrowIfCancellationRequested();
            var edit = review(current);
            cancellationToken.ThrowIfCancellationRequested();
            if (edit is null || string.Equals(edit, current, StringComparison.Ordinal))
            {
                return Result.Ok();
            }

            string updated = prefix == 0 ? edit : string.Concat("\uFEFF", edit);
            if (updated.Length > JsonConfigurationFile.MaxBytes || PolicyEncoding.GetByteCount(updated) > JsonConfigurationFile.MaxBytes)
            {
                return Result.Error("The creation-rule configuration must be at most 1 MiB.");
            }

            _ = SecretsConfigurationFile.Parse(PolicyEncoding.GetBytes(updated));
            await selected.Replace(original, updated, cancellationToken).ConfigureAwait(false);
            return Result.Ok();
        }
        catch (InvalidOperationException exception)
        {
            return Result.Error(exception.Message);
        }
        catch (Exception exception) when (exception is EncoderFallbackException or DecoderFallbackException)
        {
            return Result.Error("The creation-rule configuration must be UTF-8 text.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return Result.Error("The creation-rule configuration could not be opened or saved.");
        }
    }
}
