using System.CommandLine;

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
            print("{{HomeAssistantVerdict.HttpRejected}}", file=sys.stderr)
            sys.exit(1)
        print("{{HomeAssistantVerdict.HttpAccepted}}")
        """;

    /// <summary>Runs both native checks, reports their redacted verdicts, and removes the private configuration snapshot.</summary>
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
                ReadOnlyMemory<byte>.Empty, HomeAssistantVerdict.Configuration, ct).ConfigureAwait(false);
            var http = await engine.Check(["--interactive", image, "python", "-c", HttpScript], settings, HomeAssistantVerdict.Http, ct).ConfigureAwait(false);
            await io.Output.WriteLineAsync($"Configuration file {Describe(file)}. HTTP storage {Describe(http)}.".AsMemory(), ct).ConfigureAwait(false);
            return rejection ? file.Rejected && http.Rejected ? 0 : 1 : file.ExitCode != 0 ? file.ExitCode : http.ExitCode;
        }
        finally
        {
            snapshot.Delete(true);
        }
    }

    private static string Describe(HomeAssistantVerdict verdict) => verdict.Accepted ? "accepted" : verdict.Rejected ? "rejected" : "validator unavailable";
}
