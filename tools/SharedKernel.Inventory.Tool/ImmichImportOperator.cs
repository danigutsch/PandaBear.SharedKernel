using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Imports a folder of photographs through the server's HTTP API and proves the server took them. The source is only ever read: no code path of this command
/// deletes, moves or modifies a file, and none can be asked to. Every file is hashed first and the server is asked which checksums it holds, so a repeated import
/// uploads nothing. The proof is the server's own answer after the run, not an uploader's exit code. <c>--execute</c> uploads; without it the run rehearses.
/// </summary>
internal sealed class ImmichImportOperator(Func<HttpMessageHandler>? openTransport = null, Func<string, string?>? readSecret = null)
{
    private readonly ImmichSession session = new(openTransport, readSecret);

    /// <summary>Registers <c>import</c> under <paramref name="parent"/>.</summary>
    public static void AddCommand(Command parent, ImmichImportOperator? operation = null)
    {
        var worker = operation ?? new();
        var site = new SiteOption("Private versioned Immich declaration with a photos section that names the key and its non-administrator owner.");
        var source = new Option<string>("--source") { Required = true, Description = "The folder to import, as the camera wrote it. Always read recursively; never modified." };
        var execute = new Option<bool>("--execute") { Description = "Upload. Without it the run only reads and reports what it would upload." };
        var command = new Command("import", "Import a folder of photographs and prove the server holds every file by checksum. Never deletes, moves or modifies the source.") { site, source, execute };
        command.SetAction(async (args, ct) => await worker.Run(args.InvocationConfiguration, args.GetRequiredValue(site), args.GetRequiredValue(source), args.GetValue(execute), ct).ConfigureAwait(false));
        parent.Subcommands.Add(command);
    }

    private static string? Needs(ImmichSite site) => site.Photos?.ApiKeyRef is null ? "needs a photos section with apiKeyRef and email: an import signs in with a key limited to asset.upload and asset.statistics, never as the administrator." : null;

    private async Task<int> Run(InvocationConfiguration io, string path, string source, bool execute, CancellationToken ct)
    {
        if (!Directory.Exists(source))
        {
            await io.Error.WriteLineAsync("No such source folder.".AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        return await session.Run(io, path, Needs, async (site, api, read, token) => await Login(io, site, api, read, (source, execute), token).ConfigureAwait(false), ct).ConfigureAwait(false);
    }

    private static async Task<int> Login(InvocationConfiguration io, ImmichSite site, ImmichApi api, Func<string, string?> read, (string Source, bool Execute) request, CancellationToken ct)
    {
        var key = read(site.Photos!.ApiKeyRef!);
        if (string.IsNullOrWhiteSpace(key))
        {
            await io.Error.WriteLineAsync("The API key named by the declaration is missing from the environment.".AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        api.ApiKey = key.Trim();
        if (await ImmichCaller.Refusal(api, site.Photos.Email!, ct).ConfigureAwait(false) is { } refusal)
        {
            await io.Error.WriteLineAsync(refusal.AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        try
        {
            return await ImmichImportRun.Run(io, site.Photos, api, request.Source, request.Execute, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            await io.Error.WriteLineAsync("Stopped. The import is resumable: run the same command again and checksums skip what already landed.".AsMemory(), CancellationToken.None).ConfigureAwait(false);
            return ToolExitCodes.Failed;
        }
    }
}
