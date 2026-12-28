using System.Globalization;
using SharedKernel.ConfigurationFiles;
using SharedKernel.DevContainers;
using SharedKernel.IO;

namespace SharedKernel.Repositories;

/// <summary>Reads and validates <c>.config/sharedkernel-agents.json</c>. Errors name the file and the JSON path of the problem.</summary>
/// <remarks>Read it from the default branch, never from the changes of an agent: it decides which commands and checks run.</remarks>
public static class AgentConfigurationFile
{
    /// <summary>The path relative to the repository root.</summary>
    public const string RelativePath = ".config/sharedkernel-agents.json";

    /// <summary>Reads the settings under a repository root without following symbolic links.</summary>
    /// <param name="root">The repository root.</param>
    /// <param name="cancellationToken">The token that cancels the read.</param>
    /// <returns>The settings.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="root"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The file is missing, reached through a symbolic link, larger than 1 MiB, or not valid.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    /// <exception cref="UnauthorizedAccessException">Access to the file is denied.</exception>
    public static async Task<AgentConfiguration> Read(string root, CancellationToken cancellationToken) =>
        Validate(await JsonConfigurationFile.Read(root, RelativePath, AgentConfigurationJsonContext.Default.AgentConfiguration, cancellationToken).ConfigureAwait(false));

    /// <summary>Reads the settings from bytes, such as a file of a Git revision.</summary>
    /// <param name="content">The UTF-8 JSON.</param>
    /// <returns>The settings.</returns>
    /// <exception cref="InvalidOperationException">The content is not valid.</exception>
    public static AgentConfiguration Parse(ReadOnlySpan<byte> content) =>
        Validate(JsonConfigurationFile.Parse(content, RelativePath, AgentConfigurationJsonContext.Default.AgentConfiguration));

    private static AgentConfiguration Validate(AgentConfiguration configuration)
    {
        Require(configuration.Version is 1 or 2, "$.version must be 1 or 2.");
        Require(DevcontainerImageConfiguration.IsDigestPinned(configuration.Image), "$.image must be a container image pinned by a SHA-256 digest.");
        for (var index = 0; index < configuration.Setup.Count; index++)
        {
            RequireCommand(configuration.Setup[index], At("$.setup", index));
        }

        RequireCommand(configuration.Test, "$.test");
        Require(configuration.TestPaths.Count > 0, "$.testPaths must name at least one directory or file.");
        for (var index = 0; index < configuration.TestPaths.Count; index++)
        {
            Require(RepositoryPath.IsValid(configuration.TestPaths[index]), At("$.testPaths", index) + " must be a path relative to the repository root with '/' separators and without empty, '.', or '..' segments.");
        }

        HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < configuration.Checks.Count; index++)
        {
            var (name, command) = configuration.Checks[index];
            var path = At("$.checks", index);
            Require(!string.IsNullOrWhiteSpace(name) && !name.Any(char.IsControl), path + ".name must have text and no control characters.");
            Require(names.Add(name), path + ".name repeats a name that differs only in case.");
            RequireCommand(command, path + ".command");
        }

        if (configuration.Version == 1)
        {
            RequireVersion2(configuration.Ecosystems.Count, "$.ecosystems");
            RequireVersion2(configuration.RiskPaths.Count, "$.riskPaths");
            RequireVersion2(configuration.Scans.Count, "$.scans");
            RequireVersion2(configuration.RestoreHosts.Count, "$.restoreHosts");
            RequireVersion2(configuration.Skills.Disabled.Count, "$.skills");
            return configuration;
        }

        ValidateEcosystems(configuration.Ecosystems);
        ValidateRiskPaths(configuration.RiskPaths);
        ValidateScans(configuration.Scans);
        RequireDistinct(configuration.RestoreHosts, "$.restoreHosts", IsRestoreHost, "must be a DNS name in lower case with at least two labels, without a scheme, a port or a wildcard.");
        RequireDistinct(configuration.Skills.Disabled, "$.skills.disabled", IsName, "must be the name of a skill: lower-case letters, digits and single hyphens, at most 64 characters.");
        return configuration;
    }

    private static void ValidateEcosystems(IReadOnlyList<string> ecosystems) => RequireDistinct(
        ecosystems, "$.ecosystems", static id => RepositoryEcosystem.TryParse(id, out _), "must be one of " + string.Join(", ", RepositoryEcosystem.All) + ".");

    private static void ValidateRiskPaths(IReadOnlyDictionary<string, IReadOnlyList<string>> riskPaths)
    {
        foreach (var (name, patterns) in riskPaths)
        {
            var path = "$.riskPaths." + name;
            Require(IsName(name), path + " must be named with lower-case letters, digits and single hyphens, at most 64 characters.");
            Require(patterns.Count > 0, path + " must have at least one pattern.");
            for (var index = 0; index < patterns.Count; index++)
            {
                Require(RepositoryGlob.IsValid(patterns[index]), At(path, index) + " must be a relative path with '/' separators, in which '*', '?' and a segment '**' are wildcards.");
            }
        }
    }

    private static void ValidateScans(IReadOnlyList<AgentScan> scans)
    {
        HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < scans.Count; index++)
        {
            var (name, command, sarif) = scans[index];
            var path = At("$.scans", index);
            Require(!string.IsNullOrWhiteSpace(name) && !name.Any(char.IsControl), path + ".name must have text and no control characters.");
            Require(names.Add(name), path + ".name repeats a name that differs only in case.");
            RequireCommand(command, path + ".command");
            Require(RepositoryPath.IsValid(sarif), path + ".sarif must be a path relative to the repository root with '/' separators and without empty, '.', or '..' segments.");
        }
    }

    private static void RequireDistinct(IReadOnlyList<string> values, string path, Func<string, bool> isValid, string rule)
    {
        HashSet<string> seen = new(StringComparer.Ordinal);
        for (var index = 0; index < values.Count; index++)
        {
            Require(isValid(values[index]), At(path, index) + " " + rule);
            Require(seen.Add(values[index]), At(path, index) + " repeats an earlier entry.");
        }
    }

    private static void RequireVersion2(int count, string path) => Require(count == 0, path + " needs version 2.");

    private static bool IsName(string name) =>
        name.Length is > 0 and <= 64
        && name.All(static character => character is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-')
        && name[0] is not '-'
        && name[^1] is not '-'
        && !name.Contains("--", StringComparison.Ordinal);

    private static bool IsRestoreHost(string host) =>
        host.Length <= 253
        && host.Split('.') is { Length: >= 2 } labels
        && labels.All(static label => label.Length is > 0 and <= 63 && label[0] is not '-' && label[^1] is not '-' && label.All(static character => character is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-'))
        && !labels[^1].All(char.IsAsciiDigit);

    private static string At(string path, int index) => string.Create(CultureInfo.InvariantCulture, $"{path}[{index}]");

    private static void RequireCommand(IReadOnlyList<string> command, string path) => Require(
        command.Count > 0 && !string.IsNullOrWhiteSpace(command[0]) && command.All(static argument => !argument.Contains('\0', StringComparison.Ordinal)),
        path + " must be a program and its arguments, without null characters.");

    private static void Require(bool isValid, string problem)
    {
        if (!isValid)
        {
            throw new InvalidOperationException($"{RelativePath}: {problem}");
        }
    }
}
