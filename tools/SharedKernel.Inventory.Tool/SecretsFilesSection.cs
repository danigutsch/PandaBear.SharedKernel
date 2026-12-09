namespace SharedKernel.Inventory.Tool;

/// <summary>The <c>files</c> section: which files a site holds as sops stores, and so which files must still be encrypted.</summary>
/// <param name="Roots">The directories that must exist and are searched, as paths relative to the declaration; <c>.</c> is the declaration's own directory.</param>
/// <param name="OptionalRoots">The directories that are searched when they exist; a fresh clone without them is not a failure.</param>
/// <param name="Suffixes">The file name endings that mark a sops store.</param>
/// <param name="Skip">The directory names that are never entered.</param>
/// <param name="Exclude">The relative file paths that match a suffix without being a store.</param>
/// <param name="InputType">The store format that <c>sops</c> is told to read, so that it never guesses from the extension.</param>
internal sealed record SecretsFilesSection(
    IReadOnlyList<string> Roots,
    IReadOnlyList<string> OptionalRoots,
    IReadOnlyList<string> Suffixes,
    IReadOnlyList<string> Skip,
    IReadOnlySet<string> Exclude,
    string InputType);
