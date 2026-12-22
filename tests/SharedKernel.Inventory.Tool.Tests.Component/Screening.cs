namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Records what a command printed and the values that it must never have printed, so that a test states the check.</summary>
/// <param name="Surfaces">The texts that were visible to a reader: each is searched for every withheld value.</param>
/// <param name="Withheld">The secrets and private paths that must not appear in any surface.</param>
internal sealed record Screening(IReadOnlyList<string> Surfaces, IReadOnlyList<string> Withheld)
{
    /// <summary>Asserts that no surface contains a withheld value.</summary>
    public void ShouldHoldNoSecret()
    {
        foreach (var surface in Surfaces)
        {
            foreach (var secret in Withheld)
            {
                surface.ShouldNotContain(secret, StringComparison.Ordinal);
            }
        }
    }
}
