using System.CommandLine;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Asks <c>sops</c> about every store that a site declares. The declaration is read and the search is complete before the first question, a sweep that
/// finds nothing proves nothing, and neither does a store that cannot be judged. Exit codes: 0 every store is proven, 1 a store is not encrypted, 2 a store could not be judged.
/// </summary>
/// <param name="executables">Finds <c>sops</c>.</param>
/// <param name="processes">Runs <c>sops</c>.</param>
internal sealed class SecretsFilesOperator(IExecutableResolver executables, IProcessRunner processes)
{
    /// <summary>Creates the operator over the <c>PATH</c> and a runner that gives sops thirty seconds for each store.</summary>
    internal SecretsFilesOperator()
        : this(PathExecutableResolver.Default, new BoundedProcessRunner(TimeSpan.FromSeconds(30)))
    {
    }

    /// <summary>Runs <c>files verify</c>.</summary>
    /// <param name="io">Where the transcript goes.</param>
    /// <param name="path">The declaration file.</param>
    /// <param name="ct">Cancels the run.</param>
    internal async Task<int> Verify(InvocationConfiguration io, string path, CancellationToken ct)
    {
        SecretsHygieneSite site;
        try
        {
            site = await SecretsHygieneSite.Read(path, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (InputFailure.Handles(ex))
        {
            await io.Error.WriteLineAsync(InputFailure.Message("secrets declaration", ex).AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        if (site.Files is not { } section)
        {
            await io.Error.WriteLineAsync("The declaration has no files section, so nothing is proven.".AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        var report = new SmokeReport(io, ct);
        var found = SecretsFileFinder.Find(site.Directory, section);
        foreach (var problem in found.Problems)
        {
            await report.Add(SmokeVerdict.Unproven(problem)).ConfigureAwait(false);
        }

        if (found.Files.Count == 0)
        {
            await report.Add(SmokeVerdict.Unproven("no store was found: the search matched nothing, and a sweep that checks nothing refuses to pass")).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        var sops = executables.Find("sops");
        if (sops is null)
        {
            await report.Add(SmokeVerdict.Unproven("sops was not found on PATH. Install sops 3.9.0 or later, which has filestatus; a check that cannot ask must not answer encrypted")).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        var status = new SecretsFileStatus(sops, section.InputType, processes);
        foreach (var file in found.Files)
        {
            await report.Add(await status.Judge(file, Path.Join(site.Directory, file), ct).ConfigureAwait(false)).ConfigureAwait(false);
        }

        await io.Output.WriteLineAsync($"{found.Files.Count} store(s) asked, {(report.Failed ? "not all" : "all")} proven encrypted.".AsMemory(), ct).ConfigureAwait(false);
        return report.ExitCode;
    }
}
