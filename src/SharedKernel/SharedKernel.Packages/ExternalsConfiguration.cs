using SharedKernel.ConfigurationFiles;
using SharedKernel.Results;

namespace SharedKernel.Packages;

/// <summary>
/// The release assets that <c>.config/sharedkernel-externals.json</c> declares: archives installed as directory trees and
/// single executables, each pinned by the SHA-256 of the download and of the installed content.
/// </summary>
public sealed class ExternalsConfiguration
{
    /// <summary>The configuration path relative to the repository root.</summary>
    public const string RelativePath = ".config/sharedkernel-externals.json";

    private ExternalsConfiguration(IReadOnlyList<ExternalEntry> entries) => Entries = entries;

    /// <summary>Gets the validated entries for every platform, archives before executables.</summary>
    internal IReadOnlyList<ExternalEntry> Entries { get; }

    /// <summary>Reads and validates the configuration under <paramref name="root"/> without following symbolic links.</summary>
    /// <param name="root">The repository root directory.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>
    /// The configuration, or an <c>invalid</c> error that names the file, the JSON path and the target of the entry: the file is
    /// missing, larger than 1 MiB, or not strict JSON of version 1, or an entry is invalid. The text can hold a declared
    /// value; escape it before printing.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="root"/> is <see langword="null"/>.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">Access is denied.</exception>
    public static async Task<Result<ExternalsConfiguration>> Read(string root, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(root);
        try
        {
            var document = await JsonConfigurationFile.Read(
                root, RelativePath, ExternalsConfigurationJsonContext.Default.ExternalsConfigurationDocument, cancellationToken).ConfigureAwait(false);
            return Result.Ok(Validate(document, PathComparer()));
        }
        catch (InvalidOperationException exception)
        {
            return Result.Invalid<ExternalsConfiguration>(exception.Message, "$", exception.Message);
        }
    }

    /// <summary>Validates the entries, and that no target of a platform is another target of that platform or inside one.</summary>
    /// <param name="document">The configuration as read.</param>
    /// <param name="targets">How the file system of the home directory compares paths.</param>
    /// <exception cref="InvalidOperationException">The version or an entry is invalid.</exception>
    internal static ExternalsConfiguration Validate(ExternalsConfigurationDocument document, StringComparer targets)
    {
        try
        {
            return new ExternalsConfiguration(ExternalEntryParser.Parse(document, targets));
        }
        catch (InvalidOperationException exception)
        {
            throw new InvalidOperationException($"{RelativePath}: {exception.Message}", exception);
        }
    }

    private static StringComparer PathComparer() =>
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
}
