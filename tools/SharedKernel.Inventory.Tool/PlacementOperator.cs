using System.CommandLine;
using System.Text;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Decides where each service runs from a declared set of facts, by gates in a fixed order, and fails every service that is declared somewhere its facts
/// do not put it. It reads one declaration file and nothing else: no network and no credential. Exit codes: 0 everything agrees or a single answer was given,
/// 1 a failure, a refusal or an invalid declaration.
/// </summary>
internal static class PlacementOperator
{
    /// <summary>Checks every declared service against the facts.</summary>
    /// <param name="io">Where the report goes.</param>
    /// <param name="site">The declaration file.</param>
    /// <param name="mode">The mode that overrides the declared one for this run, or <see langword="null"/>.</param>
    /// <param name="json">Whether to write JSON.</param>
    /// <param name="ct">Cancels the run.</param>
    internal static async Task<int> Check(InvocationConfiguration io, string site, string? mode, bool json, CancellationToken ct)
    {
        if (await Load(io, site, mode, ct).ConfigureAwait(false) is not { } loaded)
        {
            return 1;
        }

        var (declaration, resolved) = loaded;

        var results = PlacementChecker.Run(declaration, resolved);
        await io.Output.WriteLineAsync((json ? PlacementReport.Json(results) : PlacementReport.Text(results)).AsMemory(), ct).ConfigureAwait(false);
        return results.All(static result => result.Ok) ? 0 : 1;
    }

    /// <summary>Answers for one service and stops.</summary>
    /// <param name="io">Where the answer goes.</param>
    /// <param name="site">The declaration file.</param>
    /// <param name="service">The service.</param>
    /// <param name="mode">The mode that overrides the declared one for this run, or <see langword="null"/>.</param>
    /// <param name="json">Whether to write JSON.</param>
    /// <param name="ct">Cancels the run.</param>
    internal static async Task<int> Advise(InvocationConfiguration io, string site, string service, string? mode, bool json, CancellationToken ct)
    {
        if (await Load(io, site, mode, ct).ConfigureAwait(false) is not { } loaded)
        {
            return 1;
        }

        var (declaration, resolved) = loaded;

        if (!declaration.Facts.TryGetValue(service, out var row))
        {
            await Refuse(io, $"{PlacementText.Clean(service)}: no placement facts. State them in the facts section of the declaration - the workflow answers from facts or not at all.", ct).ConfigureAwait(false);
            return 1;
        }

        var decision = PlacementDecision.Of(row, declaration.Hosts, resolved);
        if (decision.Refusal is not null)
        {
            await Refuse(io, decision.Refusal, ct).ConfigureAwait(false);
            return 1;
        }

        var chosen = decision.Chosen!;
        await io.Output.WriteLineAsync((json ? PlacementReport.Answer(service, chosen, resolved) : $"{service}: {chosen.Host} ({PlacementModes.Name(resolved)}, gate {chosen.Gate})").AsMemory(), ct).ConfigureAwait(false);
        return 0;
    }

    private static async Task<(PlacementDeclaration Declaration, PlacementMode Mode)?> Load(InvocationConfiguration io, string site, string? mode, CancellationToken ct)
    {
        PlacementDeclaration declaration;
        try
        {
            declaration = await PlacementDeclaration.Read(site, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or ArgumentException or NotSupportedException or DecoderFallbackException)
        {
            await Refuse(io, ex is FormatException ? "Invalid placement declaration: " + ex.Message : "Invalid placement declaration.", ct).ConfigureAwait(false);
            return null;
        }

        // An explicit mode wins even when the declared one is broken: mid-rollback, the option that overrides it has to answer whatever state the line is in.
        var resolved = PlacementModes.Parse(mode ?? declaration.Mode);
        if (resolved is null)
        {
            await Refuse(io, $"mode must be one of {PlacementText.List(PlacementModes.Names)}, not {(declaration.Mode is null ? "missing" : "'" + PlacementText.Clean(declaration.Mode) + "'")} (--mode overrides it for one run)", ct).ConfigureAwait(false);
            return null;
        }

        return (declaration, resolved.Value);
    }

    private static async Task Refuse(InvocationConfiguration io, string message, CancellationToken ct) => await io.Error.WriteLineAsync(message.AsMemory(), ct).ConfigureAwait(false);
}
