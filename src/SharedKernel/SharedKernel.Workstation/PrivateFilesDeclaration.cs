using System.Globalization;

namespace SharedKernel.Workstation;

/// <summary>Which values of a decrypted document go into which files. It names neither the document nor who can decrypt it.</summary>
/// <param name="receipt">
/// The file below the home directory that records the last delivery. It names the revision of the document and the files, and has nothing
/// that depends on a value.
/// </param>
/// <param name="files">The files. Only files of the format <c>json-member</c> can share a target.</param>
/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
public sealed class PrivateFilesDeclaration(string receipt, IReadOnlyList<PrivateFile> files)
{
    /// <summary>Gets the file that records the last delivery.</summary>
    public string Receipt { get; } = receipt ?? throw new ArgumentNullException(nameof(receipt));

    /// <summary>Gets the files.</summary>
    public IReadOnlyList<PrivateFile> Files { get; } = files ?? throw new ArgumentNullException(nameof(files));

    /// <summary>Gets each target once, in the declared order.</summary>
    internal IEnumerable<string> Targets => Files.Select(static file => file.Target).Distinct(StringComparer.Ordinal);

    /// <summary>Gets why the declaration is invalid, or <see langword="null"/>.</summary>
    internal string? Problem =>
        (DeclarationRules.IsRelativePath(Receipt) ? null : "receipt must be a path below the home directory with / separators and without empty, . or .. segments.")
        ?? (Files.Count == 0 ? "files must have at least one file." : null)
        ?? Files
            .Select(static (file, index) => (file is null ? "target is missing." : file.Problem) is { } problem ? string.Create(CultureInfo.InvariantCulture, $"files[{index}].{problem}") : null)
            .FirstOrDefault(static problem => problem is not null)
        ?? Files.GroupBy(static file => file.Target, StringComparer.OrdinalIgnoreCase).Select(static group => GroupProblem([.. group])).FirstOrDefault(static problem => problem is not null)
        ?? HomeFilesDeclaration.PlaceProblem([.. Targets, Receipt]);

    private static string? GroupProblem(PrivateFile[] group) =>
        group.Length > 1
        && (group.Any(file => file.Format != PrivateFile.JsonMember || file.Target != group[0].Target)
            || group.DistinctBy(static file => file.Name, StringComparer.Ordinal).Count() != group.Length)
            ? $"files names the target {group[0].Target} more than once, which needs the format {PrivateFile.JsonMember} and a name of its own each time."
            : null;
}
