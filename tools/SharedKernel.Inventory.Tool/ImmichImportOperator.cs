using System.CommandLine;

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
    internal static void AddCommand(Command parent, ImmichImportOperator? operation = null)
    {
        var worker = operation ?? new();
        var site = new Option<string>("--site") { Required = true, Description = "Private versioned Immich declaration with admin and photos sections." };
        var source = new Option<string>("--source") { Required = true, Description = "The folder to import, as the camera wrote it. Always read recursively; never modified." };
        var execute = new Option<bool>("--execute") { Description = "Upload. Without it the run only reads and reports what it would upload." };
        var command = new Command("import", "Import a folder of photographs and prove the server holds every file by checksum. Never deletes, moves or modifies the source.") { site, source, execute };
        command.SetAction((args, ct) => worker.Run(args.InvocationConfiguration, args.GetRequiredValue(site), args.GetRequiredValue(source), args.GetValue(execute), ct));
        parent.Subcommands.Add(command);
    }

    private static string? Needs(ImmichSite site) => site.Admin is null || site.Photos is null ? "needs both an admin and a photos section." : null;

    private async Task<int> Run(InvocationConfiguration io, string path, string source, bool execute, CancellationToken ct)
    {
        if (!Directory.Exists(source))
        {
            await io.Error.WriteLineAsync("No such source folder.".AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        return await session.Run(io, path, Needs, (site, api, read, token) => Login(io, site, api, read, (source, execute), token), ct).ConfigureAwait(false);
    }

    private static async Task<int> Login(InvocationConfiguration io, ImmichSite site, ImmichApi api, Func<string, string?> read, (string Source, bool Execute) request, CancellationToken ct)
    {
        var password = read(site.Admin!.PasswordRef);
        if (string.IsNullOrWhiteSpace(password))
        {
            await io.Error.WriteLineAsync("The administrator password named by the declaration is missing from the environment.".AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        if (!await ImmichLogin.IsInitialized(api, ct).ConfigureAwait(false) || !await ImmichLogin.Open(api, site.Admin, password, ct).ConfigureAwait(false))
        {
            await io.Error.WriteLineAsync("Immich has no administrator or refused the declared credential; run the admin commands first. Nothing was uploaded.".AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        // The session is ended on every path out, including an interrupted run, because a long import is exactly what gets killed.
        try
        {
            return await ImmichImportRun.Run(io, site.Photos!, api, request.Source, request.Execute, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            await io.Error.WriteLineAsync("Stopped. The import is resumable: run the same command again and checksums skip what already landed.".AsMemory(), CancellationToken.None).ConfigureAwait(false);
            return 130;
        }
        finally
        {
            await ImmichLogin.Close(io, api).ConfigureAwait(false);
        }
    }
}
