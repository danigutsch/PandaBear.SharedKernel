using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Decides which photograph identifiers may leave their source because every media file of each is proven on the server. The result is what photographs are
/// deleted elsewhere by, so every doubt fails closed. The command never deletes, moves or modifies anything it reads.
/// </summary>
internal sealed class ImmichWindowOperator(Func<HttpMessageHandler>? openTransport = null, Func<string, string?>? readSecret = null)
{
    private readonly ImmichSession session = new(openTransport, readSecret);

    /// <summary>Registers <c>verify-window</c> under <paramref name="parent"/>.</summary>
    public static void AddCommand(Command parent, ImmichWindowOperator? operation = null)
    {
        var worker = operation ?? new();
        var site = new SiteOption("Private versioned Immich declaration with photos.apiKeyRef.");
        var candidates = new Option<string>("--candidates") { Required = true, Description = "Identifiers allowed to leave their source, one per line." };
        var reports = new Option<string[]>("--reports") { Required = true, AllowMultipleArgumentsPerToken = true, Description = "This window's export report files (JSON)." };
        var output = new Option<string>("--out") { Required = true, Description = "Verified identifiers, one per line; only ever grows and is never written empty." };
        var command = new Command("verify-window", "List which candidates have every media file proven on the server by checksum. Reads local files and asks the server; deletes nothing.") { site, candidates, reports, output };
        command.SetAction(async (args, ct) => await worker.Run(args.InvocationConfiguration, args.GetRequiredValue(site), args.GetRequiredValue(candidates), args.GetRequiredValue(reports), args.GetRequiredValue(output), ct).ConfigureAwait(false));
        parent.Subcommands.Add(command);
    }

    private static string? NeedsKey(ImmichSite site) => site.Photos?.ApiKeyRef is null ? "has no photos.apiKeyRef." : null;

    private async Task<int> Run(InvocationConfiguration io, string path, string candidates, string[] reports, string output, CancellationToken ct)
        => await session.Run(io, path, NeedsKey, async (site, api, read, token) => await Execute(io, site, api, read, (candidates, reports, output), token).ConfigureAwait(false), ct).ConfigureAwait(false);

    private static async Task<int> Execute(InvocationConfiguration io, ImmichSite site, ImmichApi api, Func<string, string?> read, (string Candidates, string[] Reports, string Output) files, CancellationToken ct)
    {
        var key = read(site.Photos!.ApiKeyRef!);
        if (string.IsNullOrWhiteSpace(key))
        {
            await io.Error.WriteLineAsync("The API key named by the declaration is missing; export the photo owner's key, because Immich checksums are per user.".AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        if (await ImmichWindowInputs.Read(io, site.Photos.Window, files.Candidates, files.Reports, ct).ConfigureAwait(false) is not { } inputs)
        {
            return ToolExitCodes.NoResult;
        }

        api.ApiKey = key.Trim();
        if (await ImmichCaller.Refusal(api, site.Photos.Email!, ct).ConfigureAwait(false) is { } refusal)
        {
            await io.Error.WriteLineAsync(refusal.AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        return await ImmichWindowReport.Write(io, files.Output, inputs.Candidates, await ImmichWindowCheck.Run(api, site.Photos, inputs.Candidates, inputs.Rows, ct).ConfigureAwait(false), ct).ConfigureAwait(false);
    }
}
