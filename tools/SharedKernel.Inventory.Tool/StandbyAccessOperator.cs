using System.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads one declaration of the standby host's access policy and the observation next to it, and judges both directions. It reads files only.</summary>
internal static class StandbyAccessOperator
{
    /// <summary>Runs every check and prints a line for each; the exit code is 1 when any check failed or an input could not be trusted.</summary>
    internal static async Task<int> Verify(InvocationConfiguration io, string path, CancellationToken ct)
    {
        StandbyAccessDeclaration declaration;
        StandbyAccessObservation observation;
        try
        {
            declaration = await StandbyAccessReader.Read(path, ct).ConfigureAwait(false);
        }
        catch (Exception exception) when (AccessInputFailure.Handles(exception))
        {
            return await AccessInputFailure.Report(io, "access policy declaration", exception, ct).ConfigureAwait(false);
        }

        try
        {
            var bytes = await EndpointFiles.Read(declaration.File.Directory, declaration.File.Reference, ct).ConfigureAwait(false);
            observation = StandbyAccessObservation.Read(PolicyNodes.FromJson(bytes));
        }
        catch (Exception exception) when (AccessInputFailure.Handles(exception))
        {
            return await AccessInputFailure.Report(io, "standby observation", exception, ct).ConfigureAwait(false);
        }

        var report = new SmokeReport(io, ct);
        foreach (var verdict in await new StandbyAccessCheck(declaration, observation).Run(ct).ConfigureAwait(false))
        {
            await report.Add(verdict).ConfigureAwait(false);
        }

        return report.ExitCode;
    }
}
