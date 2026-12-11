using System.CommandLine;
using System.Text;
using System.Text.Json.Nodes;
using SharedKernel.IO;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Audits the live Authentik objects against the declaration. It is read-only by construction: every request is a GET list. <c>verify</c> prints
/// what no declaration accounts for and exits 1 when any such object exists. <c>export</c> writes a projection of kind, identity, owner and verdict,
/// never the objects, because a raw provider carries its client secret and the output is meant to be pasted into an issue.
/// </summary>
internal sealed class AuthentikAuditOperator(Func<HttpMessageHandler>? openTransport = null, Func<string, string?>? readSecret = null)
{
    private readonly AuthentikSession session = new(openTransport, readSecret);

    /// <summary>Registers <c>verify</c> and <c>export</c> under <paramref name="parent"/>.</summary>
    internal static void AddCommands(Command parent, AuthentikAuditOperator? operation = null)
    {
        var worker = operation ?? new();
        foreach (var verb in new[] { "verify", "export" })
        {
            var site = new Option<string>("--site") { Required = true, Description = "Private versioned Authentik declaration with an audit section and an API token reference." };
            var output = new Option<string?>("--output") { Description = "Write the export to this file, atomically and readable only by its owner, instead of standard output." };
            var command = new Command(verb, verb == "verify"
                ? "List every audited kind read-only and exit 1 when an object is neither declared, recorded live-only nor managed by Authentik."
                : "Export kind, identity, owner and verdict of every audited object as JSON. Never exports an object.") { site };
            if (verb == "export")
            {
                command.Options.Add(output);
            }

            command.SetAction((args, ct) => worker.session.Run(args.InvocationConfiguration, args.GetRequiredValue(site), ("audit", static declared => declared.Audit is not null, AuthentikRole.Operator),
                (api, declared, token) => verb == "verify"
                    ? Verify(args.InvocationConfiguration.Output, api, declared.Audit!, token)
                    : Export(args.InvocationConfiguration, api, declared.Audit!, args.GetValue(output), token), ct));
            parent.Subcommands.Add(command);
        }
    }

    private static async Task<int> Verify(TextWriter output, AuthentikApi api, AuthentikAuditDeclaration audit, CancellationToken ct)
    {
        var rows = await AuthentikAuditClassifier.Classify(api, audit, ct).ConfigureAwait(false);
        foreach (var row in rows.Where(static row => row.Verdict != AuthentikVerdict.Declared))
        {
            var detail = row.Verdict switch
            {
                AuthentikVerdict.LiveOnly => $"LIVE-ONLY {row.Kind} {row.Identity}: {audit.ReasonFor(row.Kind, row.Identity)}",
                AuthentikVerdict.Managed => $"MANAGED {row.Kind} {row.Identity}: {row.Managed}",
                _ => $"UNACCOUNTED {row.Kind} {row.Identity}"
            };
            await output.WriteLineAsync(detail.AsMemory(), ct).ConfigureAwait(false);
        }

        int Count(AuthentikVerdict verdict) => rows.Count(row => row.Verdict == verdict);
        var remainder = Count(AuthentikVerdict.Unaccounted);
        await output.WriteLineAsync($"{(remainder == 0 ? "OK" : "FAIL")} {Count(AuthentikVerdict.Declared)} declared, {Count(AuthentikVerdict.Managed)} managed by authentik, {Count(AuthentikVerdict.LiveOnly)} recorded live-only, {remainder} unaccounted".AsMemory(), ct).ConfigureAwait(false);
        return remainder == 0 ? 0 : 1;
    }

    private static async Task<int> Export(InvocationConfiguration io, AuthentikApi api, AuthentikAuditDeclaration audit, string? path, CancellationToken ct)
    {
        var rows = await AuthentikAuditClassifier.Classify(api, audit, ct).ConfigureAwait(false);
        var json = new JsonArray([.. rows.Select(static row => (JsonNode)row.Projected())]).ToJsonString();
        if (path is null)
        {
            await io.Output.WriteLineAsync(json.AsMemory(), ct).ConfigureAwait(false);
            return 0;
        }

        try
        {
            SecureFile.WriteAllBytes(path, Encoding.UTF8.GetBytes(json), overwrite: true, ct);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            await io.Error.WriteLineAsync("The export file could not be written.".AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        await io.Output.WriteLineAsync($"OK exported {rows.Count} objects".AsMemory(), ct).ConfigureAwait(false);
        return 0;
    }
}
