using System.Globalization;
using SharedKernel.IO;

namespace SharedKernel.CI;

/// <summary>Runs the Stryker.NET configs of <c>.config/sharedkernel-ci.json</c> with a <c>dotnet-stryker</c> installed on demand.</summary>
internal static class MutationTestRun
{
    private const string PackageId = "dotnet-stryker";

    /// <summary>
    /// Installs the configured <c>dotnet-stryker</c> into <c>TestResults/tools/dotnet-stryker/&lt;version&gt;</c> under the
    /// root unless it is there, then runs each config from its directory, in order, and stops at the first failure.
    /// </summary>
    /// <param name="root">The repository root.</param>
    /// <param name="mutation">The configured Stryker version and config files.</param>
    /// <param name="run">Runs a child process and returns its standard output.</param>
    /// <param name="only">The one configured config file to run, or <see langword="null"/> to run all of them.</param>
    /// <param name="shard">The shard of <paramref name="only"/> to run, as <c>index/count</c>, or <see langword="null"/> for the whole config.</param>
    /// <param name="output">Receives a line for each config and the output of each Stryker run.</param>
    /// <param name="ct">Cancels the running process.</param>
    /// <exception cref="InvalidOperationException"><paramref name="only"/> is not configured, <paramref name="shard"/> is given without it or names no shard of it, a config file is missing, or the installation or a Stryker run failed.</exception>
    public static async Task Run(
        string root,
        MutationConfiguration mutation,
        string? only,
        string? shard,
        Func<string, string[], string, CancellationToken, Task<string>> run,
        TextWriter output,
        CancellationToken ct)
    {
        var selected = Select(root, mutation, only, shard);
        var configFiles = new string[selected.Count];
        for (var index = 0; index < configFiles.Length; index++)
        {
            configFiles[index] = RepositoryPath.Parse(selected[index].Name).ResolveUnder(root);
            if (!File.Exists(configFiles[index]))
            {
                throw CiConfigurationFile.Invalid(
                    "$.mutation.configFiles[" + selected[index].Position.ToString(CultureInfo.InvariantCulture) + "] names " + selected[index].Name + ", which does not exist.");
            }
        }

        // WHY: A directory per version keeps the tool out of the tool manifest, so other tool restores never download it.
        var toolPath = Path.Combine(root, "TestResults", "tools", PackageId, mutation.StrykerVersion);
        var stryker = Path.Combine(toolPath, OperatingSystem.IsWindows() ? PackageId + ".exe" : PackageId);
        if (!File.Exists(stryker))
        {
            var installOutput = await run(
                "dotnet", ["tool", "install", PackageId, "--version", mutation.StrykerVersion, "--tool-path", toolPath], root, ct).ConfigureAwait(false);
            await output.WriteAsync(installOutput.AsMemory(), CancellationToken.None)
                .ConfigureAwait(false);
        }

        for (var index = 0; index < configFiles.Length; index++)
        {
            await output.WriteLineAsync(("==> " + selected[index].Label).AsMemory(), CancellationToken.None).ConfigureAwait(false);
            var mutationOutput = await run(
                stryker, Arguments(configFiles[index], selected[index].Mutate), Path.GetDirectoryName(configFiles[index])!, ct).ConfigureAwait(false);
            await output.WriteAsync(mutationOutput.AsMemory(), CancellationToken.None)
                .ConfigureAwait(false);
        }
    }

    private static string[] Arguments(string configFile, IReadOnlyList<string> mutate)
    {
        var arguments = new List<string>(["--config-file", Path.GetFileName(configFile)]);
        foreach (var glob in mutate)
        {
            arguments.Add("--mutate");
            arguments.Add(glob);
        }

        return [.. arguments];
    }

    private static List<(int Position, string Name, IReadOnlyList<string> Mutate, string Label)> Select(string root, MutationConfiguration mutation, string? only, string? shard)
    {
        if (shard is not null && only is null)
        {
            throw CiConfigurationFile.Invalid("--shard requires --config.");
        }

        var selected = new List<(int Position, string Name, IReadOnlyList<string> Mutate, string Label)>();
        for (var position = 0; position < mutation.ConfigFiles.Count; position++)
        {
            if (only is null || string.Equals(only, mutation.ConfigFiles[position], StringComparison.Ordinal))
            {
                var configFile = mutation.ConfigFiles[position];
                selected.Add(shard is null
                    ? (position, configFile, [], configFile)
                    : (position, configFile, MutationShards.Select(MutationShards.Of(root, configFile, mutation.ShardSourceLines), shard, configFile), configFile + " (shard " + shard + ")"));
            }
        }

        return selected.Count > 0
            ? selected
            : throw CiConfigurationFile.Invalid("--config names " + only + ", which is not in $.mutation.configFiles.");
    }
}
