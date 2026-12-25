namespace SharedKernel.CI;

/// <summary>The mutants of one config by what the tests did to them.</summary>
/// <param name="Killed">Mutants that a test failed on.</param>
/// <param name="Timeout">Mutants that made the tests run out of time.</param>
/// <param name="Survived">Mutants that every covering test passed on.</param>
/// <param name="NoCoverage">Mutants that no test runs.</param>
/// <param name="Exempt">Survived or uncovered mutants that the exemption file names.</param>
/// <param name="NotJudged">Static and pending mutants, whose result says nothing about them.</param>
internal sealed record MutationTally(int Killed, int Timeout, int Survived, int NoCoverage, int Exempt, int NotJudged)
{
    /// <summary>The share of killed and timed-out mutants among the judged ones, in percent cut to two decimals, or <see langword="null"/> without any.</summary>
    public decimal? Score =>
        Killed + Timeout + Survived + NoCoverage is var judged and > 0
            ? Math.Truncate((Killed + Timeout) * 10000m / judged) / 100m
            : null;
}
