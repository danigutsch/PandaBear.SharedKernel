namespace SharedKernel.DocumentRendering.Tests;

/// <summary>One qpdf command that the normalizer issued, with the files it left in its scratch directory.</summary>
/// <param name="Arguments">The command-line arguments.</param>
/// <param name="OutputLimit">The output byte limit the normalizer allowed for the command.</param>
/// <param name="WorkingDirectory">The private scratch directory of the command.</param>
/// <param name="Update">The text of the <c>--update-from-json</c> file, or <see langword="null" /> when the command had none.</param>
/// <param name="Files">The text of every file in the scratch directory when the command ran, by file name, for an update command.</param>
internal sealed record QpdfCall(
    IReadOnlyList<string> Arguments,
    int OutputLimit,
    string WorkingDirectory,
    string? Update,
    IReadOnlyDictionary<string, string> Files);
