namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>The outcome of one generator command.</summary>
/// <param name="Exit">The exit code.</param>
/// <param name="Output">Standard output.</param>
/// <param name="Error">Standard error.</param>
/// <param name="Screening">What was visible to a reader and what must not appear in it.</param>
internal sealed record GeneratorRun(int Exit, string Output, string Error, Screening Screening)
{
    /// <summary>Gets everything the command wrote.</summary>
    public string Transcript => Output + Error;

    /// <summary>Asserts that the command did not print the site's directory.</summary>
    public void ShouldNotLeakSecrets() => Screening.ShouldHoldNoSecret();
}
