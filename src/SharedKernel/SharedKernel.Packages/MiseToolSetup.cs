using System.Diagnostics;
using System.Text.Json;
using SharedKernel.Processes;
using SharedKernel.Results;

namespace SharedKernel.Packages;

/// <summary>Selects the declared tools in the global mise configuration of the account, which also installs them.</summary>
/// <param name="tools">The declared tools.</param>
/// <param name="programs">Finds <c>mise</c>.</param>
/// <param name="observer">Runs the read-only programs.</param>
/// <param name="installer">Runs the installing program.</param>
/// <param name="homeDirectory">The absolute directory that mise starts in, so no project configuration takes part.</param>
internal sealed class MiseToolSetup(
    IReadOnlyList<MiseTool> tools, IExecutableResolver programs, IProcessRunner observer, IProcessRunner installer, string homeDirectory)
{
    private const string Mise = "mise";

    /// <summary>Lists the tools whose active global version differs.</summary>
    public async Task<SetupObservation> Observe(CancellationToken cancellationToken)
    {
        if (tools.Count == 0)
        {
            return SetupObservation.Nothing;
        }

        if (programs.Find(Mise) is not { } mise)
        {
            return SetupObservation.Unknown($"mise was not found on PATH; these tools await it: {string.Join(", ", tools.Select(static tool => $"{tool.Name}@{tool.Version}"))}.");
        }

        var start = PackageReaderSupport.CreateStartInfo(mise, ["ls", "--global", "--json"]);
        MisePackageTools.Isolate(start, homeDirectory);
        ProcessEnvironment.RemoveForgeTokens(start);
        var (output, failure) = await PackageReaderSupport.Run(observer, start, Mise, cancellationToken).ConfigureAwait(false);
        if (failure is not null)
        {
            return SetupObservation.Unknown(failure);
        }

        try
        {
            using var listed = JsonDocument.Parse(output!.StandardOutput);
            return new SetupObservation([.. tools.Where(tool => !IsActive(tool, listed.RootElement)).Select(tool => Use(mise, tool))], []);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            return SetupObservation.Unknown("mise printed a tool list that cannot be read.");
        }
    }

    private static bool IsActive(MiseTool tool, JsonElement listed) =>
        listed.TryGetProperty(tool.Name, out var versions) && versions.EnumerateArray().Any(entry =>
            IsTrue(entry, "installed") && IsTrue(entry, "active")
            && entry.TryGetProperty("version", out var version) && tool.Accepts(version.GetString() ?? string.Empty));

    private static bool IsTrue(JsonElement entry, string property) => entry.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.True;

    private SetupStep Use(string mise, MiseTool tool) => new(
        $"select {tool.Name}@{tool.Version} with mise",
        PackageChangePrivilege.Unprivileged,
        async token =>
        {
            var start = CreateUse(mise, tool);
            var (_, failure) = await PackageReaderSupport.Run(installer, start, Mise, token).ConfigureAwait(false);
            return failure is null ? Result.Ok() : Result.Error(failure);
        });

    private ProcessStartInfo CreateUse(string mise, MiseTool tool)
    {
        var start = PackageReaderSupport.CreateStartInfo(mise, ["use", "--global", $"{tool.Name}@{tool.Version}"]);
        start.WorkingDirectory = homeDirectory;

        // WHY: An inherited setting must not turn off the signature and checksum check of a Node release. Other tools ignore it.
        start.Environment["MISE_NODE_VERIFY"] = "true";
        ProcessEnvironment.RemoveForgeTokens(start);
        return start;
    }
}
