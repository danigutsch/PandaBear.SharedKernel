using System.CommandLine;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Asks <c>sops</c> about every store that a site declares. The declaration is read and the search is complete before the first question, a sweep that
/// finds nothing is a failure, and every store that cannot be proven encrypted is one too. Exit codes: 0 every store is proven, 1 anything else.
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
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or ArgumentException)
        {
            await io.Error.WriteLineAsync((ex is FormatException ? "Invalid secrets declaration: " + ex.Message : "Invalid secrets declaration.").AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        if (site.Files is not { } section)
        {
            await io.Error.WriteLineAsync("The declaration has no files section, so nothing is proven.".AsMemory(), ct).ConfigureAwait(false);
            return 1;
        }

        var report = new SmokeReport(io, ct);
        var found = SecretsFileFinder.Find(site.Directory, section);
        foreach (var problem in found.Problems)
        {
            await report.Add(SmokeVerdict.Fail(problem)).ConfigureAwait(false);
        }

        if (found.Files.Count == 0)
        {
            await report.Add(SmokeVerdict.Fail("no store was found: the search matched nothing, and a sweep that checks nothing refuses to pass")).ConfigureAwait(false);
            return 1;
        }

        var sops = executables.Find("sops");
        if (sops is null)
        {
            await report.Add(SmokeVerdict.Fail("sops was not found on PATH. Install sops 3.9.0 or later, which has filestatus; a check that cannot ask must not answer encrypted")).ConfigureAwait(false);
            return 1;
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
