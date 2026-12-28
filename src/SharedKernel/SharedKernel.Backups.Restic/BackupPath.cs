using System.Text;

namespace SharedKernel.Backups.Restic;

/// <summary>
/// The segments of an absolute path from the root down, with the case folded for Windows. A declaration shows one Unicode form of a name, and the
/// file system can have another, so the path has every form: as it is written, composed, and decomposed.
/// </summary>
internal sealed class BackupPath
{
    /// <summary>Creates the segments of a path.</summary>
    /// <param name="platform">The platform.</param>
    /// <param name="path">The absolute path.</param>
    /// <exception cref="InvalidOperationException">The path has a character whose case cannot be folded as restic does.</exception>
    public BackupPath(string platform, string path)
    {
        // WHY: The case is folded after the change of the form, because restic folds the name that the file system has.
        Forms = [.. FormsOf(path).Select(form => platform == BackupPlatform.Windows ? BackupPlatform.FoldCase(form).Split('\\', '/') : form[1..].Split('/'))];
        Alternatives = AlternativesOf(Forms);
    }

    /// <summary>Gets the segments as they are written, composed, and decomposed.</summary>
    public string[][] Forms { get; }

    /// <summary>Gets the different forms of each segment.</summary>
    public string[][] Alternatives { get; }

    /// <summary>Gets the segments as they are written.</summary>
    public string[] Written => Forms[0];

    /// <summary>Returns a text as it is written, composed, and decomposed.</summary>
    public static string[] FormsOf(string text) => [text, text.Normalize(NormalizationForm.FormC), text.Normalize(NormalizationForm.FormD)];

    /// <summary>Returns the different forms of each segment.</summary>
    public static string[][] AlternativesOf(string[][] forms) =>
        [.. forms[0].Select((_, index) => forms.Select(form => form[index]).Distinct(StringComparer.Ordinal).ToArray())];

    /// <summary>Returns every path that has one of the forms of each segment, or <see langword="null"/> when there are more than a limit.</summary>
    public IReadOnlyList<string[]>? Combinations(int limit)
    {
        List<string[]> paths = [[]];
        foreach (var segment in Alternatives)
        {
            if (paths.Count * segment.Length > limit)
            {
                return null;
            }

            paths = [.. paths.SelectMany(path => segment.Select(form => (string[])[.. path, form]))];
        }

        return paths;
    }

    /// <summary>Reports whether the path is a directory or below it, as both are written.</summary>
    public bool IsWithin(BackupPath directory) => Written.AsSpan().StartsWith(directory.Written);

    /// <summary>Reports whether the path is a directory or below it, whatever the form of the characters.</summary>
    public bool CanBeWithin(BackupPath directory) => Forms[1].AsSpan().StartsWith(directory.Forms[1]);
}
