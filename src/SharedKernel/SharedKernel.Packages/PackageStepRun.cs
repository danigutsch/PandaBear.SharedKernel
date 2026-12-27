using SharedKernel.Results;

namespace SharedKernel.Packages;

/// <summary>One apply of a <see cref="PackageSetup"/> that the changes of one observation share, because the setup applies everything at once.</summary>
/// <param name="apply">Applies the setup.</param>
/// <param name="planned">The descriptions of the planned changes.</param>
internal sealed class PackageStepRun(Func<CancellationToken, Task<PackageSetupReport>> apply, IReadOnlyCollection<string> planned)
{
    private Task<PackageSetupReport>? _run;
    private bool _hasReportedOthers;

    /// <summary>Returns the outcome of a planned change. The first one also carries the failures that no planned change describes.</summary>
    /// <param name="description">The description of the change.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    public async Task<Result> Change(string description, CancellationToken cancellationToken)
    {
        var report = await Report(cancellationToken).ConfigureAwait(false);
        var failures = PackageStepText.Failures(report);
        string[] reasons =
        [
            .. failures.Where(failure => failure.Description == description).Select(static failure => failure.Reason),
            .. _hasReportedOthers ? [] : failures.Where(failure => !planned.Contains(failure.Description)).Select(static failure => $"{failure.Description}: {failure.Reason}"),
        ];
        _hasReportedOthers = true;
        return reasons.Length == 0 ? Result.Ok() : Result.Error(string.Join("; ", reasons));
    }

    /// <summary>Returns whether a problem of the plan is gone after the run.</summary>
    /// <param name="problem">The text of the problem.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    public async Task<Result> Problem(string problem, CancellationToken cancellationToken)
    {
        var report = await Report(cancellationToken).ConfigureAwait(false);
        return PackageStepText.Problems(report.Remaining).Contains(problem) ? Result.Error("It is still not known.") : Result.Ok();
    }

    private async Task<PackageSetupReport> Report(CancellationToken cancellationToken)
    {
        _run ??= apply(cancellationToken);
        return await _run.ConfigureAwait(false);
    }
}
