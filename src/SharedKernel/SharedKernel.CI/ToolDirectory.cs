using System.Diagnostics;
using System.Text.Json;
using SharedKernel.Processes;
using SharedKernel.Versioning;

namespace SharedKernel.CI;

/// <summary>Reads and changes the .NET tools of one directory with <c>dotnet tool --tool-path</c>.</summary>
/// <param name="machine">Runs <c>dotnet</c>.</param>
/// <param name="root">The working directory of <c>dotnet</c>.</param>
/// <param name="path">The tool directory, which does not have to exist.</param>
internal sealed class ToolDirectory(CiMachine machine, string root, string path)
{
    /// <summary>The time limit of one <c>dotnet tool</c> run, which installs from a local directory.</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromMinutes(5);

    /// <summary>Returns the installed tools by package ID.</summary>
    /// <exception cref="InvalidDataException">The answer of <c>dotnet</c> is not the documented JSON.</exception>
    public async Task<Dictionary<string, InstalledTool>> List(CancellationToken ct)
    {
        Dictionary<string, InstalledTool> tools = new(StringComparer.OrdinalIgnoreCase);
        if (!Directory.Exists(path))
        {
            return tools;
        }

        var answer = await Dotnet(["tool", "list", "--tool-path", path, "--format", "json"], null, ct).ConfigureAwait(false);
        try
        {
            using var document = JsonDocument.Parse(answer);
            foreach (var tool in document.RootElement.GetProperty("data").EnumerateArray())
            {
                tools[tool.GetProperty("packageId").GetString()!] = new InstalledTool(
                    tool.GetProperty("version").GetString()!,
                    [.. tool.GetProperty("commands").EnumerateArray().Select(static command => command.GetString()!)]);
            }
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new InvalidDataException($"The answer of dotnet tool list is not valid: {exception.Message}", exception);
        }

        return tools;
    }

    /// <summary>
    /// Reports whether every command of <paramref name="tool"/> exists and its stored package has the hash <paramref name="sha256"/>.
    /// <c>dotnet tool list</c> reads only the store, so it also lists a tool whose update was killed before the commands were
    /// created, and it cannot tell another build of the same version apart.
    /// </summary>
    public async Task<bool> IsIntact(string id, InstalledTool tool, string sha256, CancellationToken ct)
    {
        if (tool.Commands.Any(command => !File.Exists(Path.Combine(path, command)) && !File.Exists(Path.Combine(path, command + ".exe"))))
        {
            return false;
        }

        var package = StoredPackage(id, tool.Version);
        return File.Exists(package) && string.Equals(await CandidateManifest.HashPackage(package, ct).ConfigureAwait(false), sha256, StringComparison.Ordinal);
    }

    /// <summary>Installs <paramref name="version"/> of a tool, whichever other version is present.</summary>
    /// <param name="id">The package ID.</param>
    /// <param name="version">The version to install.</param>
    /// <param name="configuration">The NuGet configuration that names the only source.</param>
    /// <param name="packages">The directory that serves as the package cache.</param>
    /// <param name="ct">Stops <c>dotnet</c>.</param>
    public async Task Update(string id, string version, string configuration, string packages, CancellationToken ct) =>
        await Dotnet(["tool", "update", id, "--tool-path", path, "--version", version, "--allow-downgrade", "--configfile", configuration], packages, ct).ConfigureAwait(false);

    /// <summary>Removes a tool.</summary>
    public async Task Uninstall(string id, CancellationToken ct) =>
        await Dotnet(["tool", "uninstall", id, "--tool-path", path], null, ct).ConfigureAwait(false);

    private string StoredPackage(string id, string version)
    {
        var (name, folder) = (id.ToLowerInvariant(), version.ToLowerInvariant());
        return Path.Combine(path, ".store", name, folder, name, folder, $"{name}.{folder}.nupkg");
    }

    private async Task<string> Dotnet(string[] arguments, string? packages, CancellationToken ct) =>
        await machine.Run("dotnet", arguments, root, Timeout, start => Configure(start, packages), null, ct).ConfigureAwait(false);

    private static void Configure(ProcessStartInfo start, string? packages)
    {
        ProcessEnvironment.RemoveForgeTokens(start);

        // WHY: The first run of an SDK prints a welcome text, which would stand before the JSON of the list, creates a
        // development certificate, and changes the PATH of the account. Every run sends usage data.
        start.Environment["DOTNET_NOLOGO"] = "1";
        start.Environment["DOTNET_GENERATE_ASPNET_CERTIFICATE"] = "false";
        start.Environment["DOTNET_ADD_GLOBAL_TOOLS_TO_PATH"] = "false";
        start.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        if (packages is not null)
        {
            start.Environment["NUGET_PACKAGES"] = packages;
        }
    }
}
