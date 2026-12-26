using System.Globalization;

namespace SharedKernel.Workstation;

/// <summary>The drop-in files of units of the system manager.</summary>
/// <param name="files">The files, at least one. Each file is named once.</param>
/// <exception cref="ArgumentNullException"><paramref name="files"/> is <see langword="null"/>.</exception>
public sealed class SystemdDropInsDeclaration(IReadOnlyList<SystemdDropInEntry> files)
{
    /// <summary>Gets the files.</summary>
    public IReadOnlyList<SystemdDropInEntry> Files { get; } = files ?? throw new ArgumentNullException(nameof(files));

    /// <summary>Gets why the declaration is invalid, or <see langword="null"/>.</summary>
    internal string? Problem
    {
        get
        {
            if (Files.Count == 0)
            {
                return "files must have at least one entry.";
            }

            for (var index = 0; index < Files.Count; index++)
            {
                // WHY: JSON can hold null entries in spite of the type.
                var problem = Files[index] is { } file ? file.Problem : "unit is missing.";
                if (problem is not null)
                {
                    return string.Create(CultureInfo.InvariantCulture, $"files[{index}].{problem}");
                }
            }

            var repeated = Files.CountBy(static file => file.Path).FirstOrDefault(static path => path.Value > 1).Key;
            return repeated is null ? null : $"files names {repeated} more than once.";
        }
    }
}
