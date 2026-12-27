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

    private const string Use = $"{RelativePath} decides which programs are installed";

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

    /// <summary>
    /// Reads and validates the configuration for a run that starts installed programs later. Only the running account or root may be able to
    /// change the file or a directory above it, as <see cref="PackagesConfiguration.ReadTrusted"/> describes, also on Windows.
    /// </summary>
    /// <param name="root">The absolute repository root directory. Except on Windows, its path must not lead through a symbolic link.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The configuration.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="root"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">
    /// Another account can change the file or a directory above it, a symbolic link is on the path, or the file is missing, larger than 1 MiB, or
    /// invalid.
    /// </exception>
    /// <exception cref="IOException">The file or a directory cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">Access is denied.</exception>
    public static async Task<ExternalsConfiguration> ReadTrusted(string root, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(root);
        var content = await RepositoryFile.ReadConfiguration(root, RelativePath, Use, checksWindows: true, cancellationToken).ConfigureAwait(false);
        return Validate(JsonConfigurationFile.Parse(content, RelativePath, ExternalsConfigurationJsonContext.Default.ExternalsConfigurationDocument), PathComparer());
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
