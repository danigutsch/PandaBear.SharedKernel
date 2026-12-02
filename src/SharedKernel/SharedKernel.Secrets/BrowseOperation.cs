using System.Text.RegularExpressions;
using SharedKernel.IO;
using SharedKernel.Results;

namespace SharedKernel.Secrets;

/// <summary>Read-only discovery and metadata for encrypted files in a repository.</summary>
internal static class BrowseOperation
{
    private const string AgeExtension = ".age";

    /// <summary>Lists supported file candidates in ordinal path order without reading them.</summary>
    public static IReadOnlyList<string> Files(string root, CancellationToken cancellationToken)
    {
        List<string> candidates = [];
        foreach (var entry in SopsFileFinder.Find(root, cancellationToken))
        {
            if (entry.Kind == ScanEntryKind.File && (IsAgePath(entry.RelativePath) || IsSopsPath(entry.RelativePath)))
            {
                candidates.Add(entry.RelativePath);
            }
        }

        return candidates.AsReadOnly();
    }

    /// <summary>Reads the selected file's public metadata without starting a provider process.</summary>
    public static async Task<Result<SecretFileMetadata>> Inspect(string root, string file, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            if (IsAgePath(file))
            {
                string absolutePath = RepositoryPath.Parse(file).ResolveUnder(root);
                return File.Exists(absolutePath)
                    ? Result.Ok(new SecretFileMetadata(SecretFileKind.Age, null, null))
                    : Result.Error<SecretFileMetadata>("The age file is unavailable.");
            }

            var (path, recipients) = await RecipientsOperation.Read(root, file, cancellationToken).ConfigureAwait(false);
            var rules = await SecretsConfigurationFile.Read(root, cancellationToken).ConfigureAwait(false);
            return Result.Ok(new SecretFileMetadata(SecretFileKind.Sops, rules.FirstMatch(path), recipients));
        }
        catch (InvalidOperationException exception)
        {
            return Result.Error<SecretFileMetadata>(exception.Message);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or RegexMatchTimeoutException)
        {
            return Result.Error<SecretFileMetadata>("The encrypted file or its creation rule could not be read.");
        }
    }

    /// <summary>Identifies a repository-relative standalone age file suitable for the browser.</summary>
    internal static bool IsAgePath(string path) =>
        path.EndsWith(AgeExtension, StringComparison.OrdinalIgnoreCase)
        && RepositoryPath.IsValid(path)
        && !path.Any(char.IsControl)
        && !path.Split('/').Contains(".git", StringComparer.OrdinalIgnoreCase);

    private static bool IsSopsPath(string candidate)
    {
        var path = EncryptedFilePath.Create(candidate);
        return path.IsSuccess && path.Value.Format is not null;
    }
}
