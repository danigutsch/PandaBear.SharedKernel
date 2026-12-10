namespace SharedKernel.Mediator.Benchmarks;

/// <summary>How one measurement of a suite compares with its baseline.</summary>
internal enum AnalyzerSuiteOutcome
{
    /// <summary>Every gated value is inside its band.</summary>
    Passed,

    /// <summary>Only the timing ratio is outside its band, which noise can cause; the suite is measured once more.</summary>
    TimingExceeded,

    /// <summary>The diagnostic count or the allocation is outside its band, or the baseline entry is unusable; never retried.</summary>
    Failed,
}
