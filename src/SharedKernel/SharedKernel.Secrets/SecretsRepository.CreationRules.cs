using System.Text;
using SharedKernel.ConfigurationFiles;
using SharedKernel.IO;
using SharedKernel.Results;

namespace SharedKernel.Secrets;

public sealed partial class SecretsRepository
{
    private static readonly UTF8Encoding PolicyEncoding = new(false, true);

    /// <summary>Reviews the current creation rules and saves an explicit edit after validating the complete version-one policy.</summary>
    /// <param name="review">Receives the existing valid configuration as JSON. Return replacement JSON to save, or null to cancel.</param>
    /// <param name="cancellationToken">Cancels reading and save preparation.</param>
    /// <returns>Success for a saved edit, cancellation by the reviewer, or unchanged text. Refuses an invalid policy or competing change.</returns>
    /// <remarks>The configuration must already exist. Rule order is significant. This operation only updates the policy; existing encrypted documents keep their recipients.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="review"/> is null.</exception>
    public async Task<Result> EditCreationRules(Func<string, string?> review, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(review);
        cancellationToken.ThrowIfCancellationRequested();
        var path = RepositoryPath.Parse(SecretsConfigurationFile.RelativePath);
        try
        {
            var original = await ReviewedFile.Read(_root, path, JsonConfigurationFile.MaxBytes, cancellationToken).ConfigureAwait(false);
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
            await ReviewedFile.Replace(_root, path, original, updated, _programs.FileReadTimeout, cancellationToken).ConfigureAwait(false);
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
