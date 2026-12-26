using System.Globalization;

namespace SharedKernel.Workstation;

/// <summary>The files below <c>/etc</c> that root installs from the repository.</summary>
/// <param name="files">The files, at least one. Each target is named once.</param>
/// <param name="updateDconf">Whether <c>dconf update</c> runs after a change, which keyfiles below <c>/etc/dconf/db</c> need.</param>
/// <exception cref="ArgumentNullException"><paramref name="files"/> is <see langword="null"/>.</exception>
public sealed class SystemFilesDeclaration(IReadOnlyList<SystemFileEntry> files, bool updateDconf = false)
{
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
                var problem = Files[index] is { } file ? file.Problem : "source is missing.";
                if (problem is not null)
                {
                    return string.Create(CultureInfo.InvariantCulture, $"files[{index}].{problem}");
                }
            }

            var repeated = Files.CountBy(static file => file.Target).FirstOrDefault(static target => target.Value > 1).Key;
            return repeated is null ? null : $"files names {repeated} more than once.";
        }
    }
}
