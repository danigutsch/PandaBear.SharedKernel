using System.CommandLine;
using System.Text.Json;
using SharedKernel.IO;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Builds read-only storage observation commands.</summary>
internal static class StorageCommandLine
{
    /// <summary>Creates the storage command and its read-only pool resolver.</summary>
    public static Command Create()
    {
        var input = new Option<string>("--input") { Required = true, Description = "Versioned discovery JSON file, or '-' for standard input." };
        var resolve = new Command("resolve-pools", "Resolve native TrueNAS pool GUIDs and disk facts for review.") { input };
        resolve.SetAction(async (parsed, token) => await Run(parsed.InvocationConfiguration, parsed.GetRequiredValue(input), token).ConfigureAwait(false));
        return new Command("storage", "Reconcile a site's declared storage with appliance observations.") { resolve, BundleReadbackCommand.Create(), SnapshotCommandLine.Create(), PoolPlanCommandLine.Create() };
    }

    private static async Task<int> Run(InvocationConfiguration invocation, string input, CancellationToken token)
    {
        const int limit = 8 * 1024 * 1024;
        try
        {
            using var source = input == "-" ? Console.OpenStandardInput() : File.OpenRead(input);
            var bytes = await BoundedReader.ReadToEnd(source, limit, token).ConfigureAwait(false)
                ?? throw new InvalidDataException("The storage snapshot exceeds 8 MiB.");
            using var snapshot = JsonDocument.Parse(bytes, new JsonDocumentOptions { AllowDuplicateProperties = false });
            var result = PoolDiscovery.Resolve(snapshot.RootElement);
            await invocation.Output.WriteLineAsync(result.ToJsonString().AsMemory(), token).ConfigureAwait(false);
            return 0;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            var diagnostic = exception is InvalidDataException ? exception.Message : "The storage snapshot could not be read as JSON.";
            await invocation.Error.WriteLineAsync(diagnostic.AsMemory(), token).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }
    }
}
