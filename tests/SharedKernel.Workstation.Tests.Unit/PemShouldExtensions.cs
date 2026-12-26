namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Assertions about texts that must not have a part of a certificate or a key.</summary>
internal static class PemShouldExtensions
{
    /// <summary>Asserts that a text has no line of the PEM blocks.</summary>
    public static void ShouldQuoteNoneOf(this string actual, params string[] pem)
    {
        foreach (var line in pem.SelectMany(static text => text.Split('\n')).Where(static line => line.Length > 0 && line[0] != '-'))
        {
            actual.ShouldNotContain(line, StringComparison.Ordinal);
        }
    }
}
