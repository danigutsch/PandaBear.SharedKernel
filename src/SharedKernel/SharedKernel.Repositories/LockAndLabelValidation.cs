using System.Globalization;
using SharedKernel.Forge;
using SharedKernel.IO;

namespace SharedKernel.Repositories;

/// <summary>Validates the lock file policy and the label list of the consumer configuration.</summary>
internal static class LockAndLabelValidation
{
    /// <summary>Validates the runtime identifier rules of the lock policy.</summary>
    /// <exception cref="InvalidOperationException">A rule is invalid.</exception>
    public static void ValidateLockRuntimeIdentifiers(IReadOnlyList<LockRuntimeIdentifierRule> rules)
    {
        HashSet<string> seen = new(StringComparer.Ordinal);
        for (var index = 0; index < rules.Count; index++)
        {
            var path = string.Create(CultureInfo.InvariantCulture, $"$.lockRuntimeIdentifiers[{index}]");
            var (project, identifiers) = rules[index];
            if (!RepositoryPath.IsValid(project) || !project.EndsWith("proj", StringComparison.Ordinal))
            {
                throw ConsumerConfigurationFile.Invalid(path + ".project must be a repository-relative project file path with '/' separators and without empty, '.', or '..' segments.");
            }

            if (!seen.Add(project))
            {
                throw ConsumerConfigurationFile.Invalid(path + ".project repeats a project.");
            }

            if (identifiers.Count == 0 || identifiers.Any(static identifier => identifier.Length == 0 || !identifier.All(static character => char.IsAsciiLetterOrDigit(character) || character is '-' or '.' or '_')))
            {
                throw ConsumerConfigurationFile.Invalid(path + ".runtimeIdentifiers must name at least one runtime identifier of letters, digits, '-', '.' and '_', such as linux-x64.");
            }
        }
    }

    /// <summary>Validates the project paths that keep no lock file.</summary>
    /// <exception cref="InvalidOperationException">A project path is invalid or repeated.</exception>
    public static void ValidateLockExemptProjects(IReadOnlyList<string> projects)
    {
        HashSet<string> seen = new(StringComparer.Ordinal);
        for (var index = 0; index < projects.Count; index++)
        {
            var path = string.Create(CultureInfo.InvariantCulture, $"$.lockExemptProjects[{index}]");
            var project = projects[index];
            if (!RepositoryPath.IsValid(project) || !project.EndsWith("proj", StringComparison.Ordinal))
            {
                throw ConsumerConfigurationFile.Invalid(path + " must be a repository-relative project file path with '/' separators and without empty, '.', or '..' segments.");
            }

            if (!seen.Add(project))
            {
                throw ConsumerConfigurationFile.Invalid(path + " repeats a project.");
            }
        }
    }

    // GitHub limits label names to 50 and descriptions to 100 characters, and matches names ignoring case.
    /// <summary>Validates the repository labels, whose names GitHub matches without regard to case.</summary>
    /// <exception cref="InvalidOperationException">A label is invalid or repeated.</exception>
    public static void Validate(IReadOnlyList<RepositoryLabel> labels)
    {
        if (labels.Count == 0)
        {
            throw ConsumerConfigurationFile.Invalid("$.labels must name at least one label.");
        }

        HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < labels.Count; index++)
        {
            var (name, color, description) = labels[index];
            var path = string.Create(CultureInfo.InvariantCulture, $"$.labels[{index}]");
            if (name.Length is 0 or > 50 || name.Any(char.IsControl) || name.Trim().Length != name.Length)
            {
                throw ConsumerConfigurationFile.Invalid(path + ".name must be 1 to 50 characters without control characters or surrounding white space.");
            }

            if (!names.Add(name))
            {
                throw ConsumerConfigurationFile.Invalid(path + ".name repeats a label name that differs only in case.");
            }

            if (color.Length != 6 || !color.All(char.IsAsciiHexDigit))
            {
                throw ConsumerConfigurationFile.Invalid(path + ".color must be six hexadecimal digits without '#'.");
            }

            if (description.Length > 100 || description.Any(char.IsControl))
            {
                throw ConsumerConfigurationFile.Invalid(path + ".description must be at most 100 characters without control characters.");
            }
        }
    }
}
