using System.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Reads one declaration of an access policy and the observation next to it, and judges both directions: what is declared against what is observed,
/// and what is observed against what is declared. It reads files only. The declaration is validated completely before the observation or any pin file
/// is read, and an input that cannot be read is a failure, never a pass.
/// </summary>
internal static class AppAccessOperator
{
    /// <summary>Runs every check and prints a line for each; the exit code is 1 when any check failed or an input could not be trusted.</summary>
    internal static async Task<int> Verify(InvocationConfiguration io, string path, CancellationToken ct)
    {
        AppAccessDeclaration declaration;
        AppAccessObservation observation;
        try
        {
            declaration = await AppAccessReader.Read(path, ct).ConfigureAwait(false);
        }
        catch (Exception exception) when (AccessInputFailure.Handles(exception))
        {
            return await AccessInputFailure.Report(io, "access policy declaration", exception, ct).ConfigureAwait(false);
        }

        try
        {
            var bytes = await EndpointFiles.Read(declaration.File.Directory, declaration.File.Reference, ct).ConfigureAwait(false);
            observation = AppAccessObservation.Read(PolicyNodes.FromJson(bytes));
        }
        catch (Exception exception) when (AccessInputFailure.Handles(exception))
        {
            return await AccessInputFailure.Report(io, "app observation", exception, ct).ConfigureAwait(false);
        }

        var report = new SmokeReport(io, ct);
        foreach (var verdict in await Verdicts(declaration, observation, ct).ConfigureAwait(false))
        {
            await report.Add(verdict).ConfigureAwait(false);
        }

        return report.ExitCode;
    }

    private static async Task<IEnumerable<SmokeVerdict>> Verdicts(AppAccessDeclaration declaration, AppAccessObservation observation, CancellationToken ct)
    {
        var verdicts = new List<SmokeVerdict>();
        verdicts.AddRange(await new AppPolicyCheck(declaration, observation, new AppPinCheck(declaration.File.Directory)).Run(ct).ConfigureAwait(false));
        verdicts.AddRange(new AppAccessCoverage(declaration, observation).Run());
        if (declaration.Tiers is { } tiers)
        {
            verdicts.AddRange(AppTierCheck.Run(tiers, observation));
        }

        if (declaration.Placement is { } placement)
        {
            verdicts.AddRange(AppPlacementCheck.Run(placement, declaration.Schema, observation));
            verdicts.AddRange(AppPlacementCrosscheck.Run(placement, observation));
        }

        return verdicts;
    }
}
