using System.Globalization;

namespace SharedKernel.Workstation;

/// <summary>The files below <c>/etc</c> that root installs from the repository.</summary>
/// <param name="files">The files, at least one. Each target is named once.</param>
/// <param name="updateDconf">Whether <c>dconf update</c> runs after a change, which keyfiles below <c>/etc/dconf/db</c> need.</param>
/// <param name="otherTargets">
/// The targets that are not a keyfile, a lock, or a profile of dconf. Each is the exact path of one of the files, never a directory or a
/// pattern. Places that give root access by themselves and those of other steps stay refused.
/// </param>
/// <exception cref="ArgumentNullException"><paramref name="files"/> is <see langword="null"/>.</exception>
public sealed class SystemFilesDeclaration(IReadOnlyList<SystemFileEntry> files, bool updateDconf = false, IReadOnlyList<string>? otherTargets = null)
{
    /// <summary>Gets the exact targets that are not files of dconf.</summary>
    public IReadOnlyList<string> OtherTargets { get; } = otherTargets ?? [];

    /// <summary>Gets the files.</summary>
    public IReadOnlyList<SystemFileEntry> Files { get; } = files ?? throw new ArgumentNullException(nameof(files));

    /// <summary>Gets whether <c>dconf update</c> runs after a change.</summary>
    public bool UpdateDconf { get; } = updateDconf;

    /// <summary>Gets why the declaration is invalid, or <see langword="null"/>.</summary>
    internal string? Problem
    {
        get
        {
            if (Files.Count == 0)
            {
                return "files must name at least one file.";
            }

            for (var index = 0; index < Files.Count; index++)
            {
                var problem = Files[index] switch
                {
                    null => "source is missing.",
                    { Problem: { } reason } => reason,
                    { IsForDconf: false } file when !OtherTargets.Contains(file.Target, StringComparer.Ordinal) =>
                        $"target {file.Target} is not a keyfile, a lock, or a profile of dconf, so otherTargets must name it exactly.",
                    _ => null,
                };
                if (problem is not null)
                {
                    return string.Create(CultureInfo.InvariantCulture, $"files[{index}].{problem}");
                }
            }

            var repeated = Files.CountBy(static file => file.Target).FirstOrDefault(static target => target.Value > 1).Key;
            return repeated is null ? OtherTargetsProblem() : $"files names {repeated} more than once.";
        }
    }

    /// <summary>Checks the names by themselves. A name without a file would permit a target that nobody reviews when a file gets it later.</summary>
    private string? OtherTargetsProblem()
    {
        var problem = DeclarationRules.Entries(OtherTargets, "otherTargets", "an absolute path of a file below /etc", SystemFileEntry.IsBelowEtc);
        var unused = problem is null ? OtherTargets.FirstOrDefault(name => !Files.Any(file => file.Target == name)) : null;
        return unused is null ? problem : $"otherTargets names {unused}, which is not the target of a file.";
    }
}
