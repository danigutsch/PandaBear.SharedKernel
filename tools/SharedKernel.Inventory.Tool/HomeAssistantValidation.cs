using System.CommandLine;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Checks an isolated snapshot of the delivered YAML and the independent native HTTP store schema.</summary>
internal static class HomeAssistantValidation
{
    // Home Assistant exposes the HTTP storage validator in Python inside the supplied native image.
    // Perform the import and JSON decoding outside the schema exception handler so they cannot confirm a rejection.
    private const string HttpScript = $$"""
        import json, sys
        from homeassistant.components.http.config import HTTP_STORAGE_SCHEMA
        from voluptuous import Invalid
        settings = json.load(sys.stdin)
        if not isinstance(settings, dict):
            sys.exit(2)
        try:
            HTTP_STORAGE_SCHEMA(settings)
        except Invalid:
            print("{{HomeAssistantValidators.HttpRejected}}", file=sys.stderr)
            sys.exit(1)
        print("{{HomeAssistantValidators.HttpAccepted}}")
        """;

    /// <summary>Runs both native checks, reports their redacted verdicts, and removes the private configuration snapshot.</summary>
    /// <returns>The highest exit code of the two verdicts; with <paramref name="rejection"/>, success when both validators reject their input.</returns>
    /// <exception cref="IOException">The snapshot cannot be created or mounted by the local engine.</exception>
    internal static async Task<int> Run(InvocationConfiguration io, HomeAssistantPodman engine, string image, byte[] configuration,
        byte[] settings, bool rejection, CancellationToken ct)
    {
        var snapshot = Directory.CreateTempSubdirectory("ha-configuration-");
        try
        {
            if (!OperatingSystem.IsWindows() && snapshot.FullName.Contains(':', StringComparison.Ordinal))
            {
                throw new IOException("The temporary path cannot form a local Podman volume.");
            }

            await File.WriteAllBytesAsync(Path.Join(snapshot.FullName, "configuration.yaml"), configuration, ct).ConfigureAwait(false);
            var file = await engine.Check(["--volume", $"{snapshot.FullName}:/config:ro,z", image, "python", "-m", "homeassistant", "--script", "check_config", "-c", "/config"],
                ReadOnlyMemory<byte>.Empty, HomeAssistantValidators.Configuration, ct).ConfigureAwait(false);
            var http = await engine.Check(["--interactive", image, "python", "-c", HttpScript], settings, HomeAssistantValidators.Http, ct).ConfigureAwait(false);
            await io.Output.WriteLineAsync($"Configuration file {file.Message}. HTTP storage {http.Message}.".AsMemory(), ct).ConfigureAwait(false);
            var exit = Math.Max(file.ExitCode, http.ExitCode);
            return !rejection || exit == ToolExitCodes.NoResult ? exit
                : file.Passed || http.Passed ? ToolExitCodes.Failed : ToolExitCodes.Success;
        }
        finally
        {
            snapshot.Delete(true);
        }
    }
}
