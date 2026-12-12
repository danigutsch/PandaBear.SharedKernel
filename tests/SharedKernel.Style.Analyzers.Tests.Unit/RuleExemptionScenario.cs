namespace SharedKernel.Style.Analyzers.Tests.Unit;

/// <summary>Builds sources for the SKSTYLE029 tests.</summary>
internal static class RuleExemptionScenario
{
    /// <summary>Returns a method that carries the attribute, with the exemption namespace, an alias, and a constants class in scope.</summary>
    /// <param name="attribute">The attribute under test, with brackets.</param>
    public static string Source(string attribute) => $$"""
        using SharedKernel.CodeAnalysis;
        using Exempt = SharedKernel.CodeAnalysis.RuleExemptionAttribute;

        public static class Rules
        {
            public const string Elided = "SKSTYLE021";
            public const string Reason = "Callers rely on the synchronous argument check.";
            public const string Pending = "Pending";
        }

        public static class Loader
        {
            {{attribute}}
            public static Task<int> Load(string key) => Task.FromResult(key.Length);
        }
        """;
}
