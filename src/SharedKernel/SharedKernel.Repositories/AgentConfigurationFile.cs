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
        Require(configuration.Version == 1, "$.version must be 1.");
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

        return configuration;
    }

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
