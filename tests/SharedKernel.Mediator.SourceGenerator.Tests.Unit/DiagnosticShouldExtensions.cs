using System.Globalization;
using Microsoft.CodeAnalysis;

namespace SharedKernel.Mediator.SourceGenerator.Tests.Unit;

/// <summary>Assertions about the diagnostics a generator run reported.</summary>
internal static class DiagnosticShouldExtensions
{
    /// <summary>Asserts that one diagnostic has the id and names every fragment in its invariant message.</summary>
    /// <param name="diagnostics">The reported diagnostics.</param>
    /// <param name="id">The expected diagnostic id.</param>
    /// <param name="messageFragments">The texts the same message must contain, compared ordinally.</param>
    public static void ShouldReport(this IEnumerable<Diagnostic> diagnostics, string id, params string[] messageFragments) =>
        diagnostics.ShouldContain(
            diagnostic => string.Equals(diagnostic.Id, id, StringComparison.Ordinal)
                && Array.TrueForAll(
                    messageFragments,
                    fragment => diagnostic.GetMessage(CultureInfo.InvariantCulture).Contains(fragment, StringComparison.Ordinal)),
            $"Expected {id} naming [{string.Join(", ", messageFragments)}].");

    /// <summary>Asserts that no diagnostic has the id.</summary>
    /// <param name="diagnostics">The reported diagnostics.</param>
    /// <param name="id">The diagnostic id.</param>
    public static void ShouldNotReport(this IEnumerable<Diagnostic> diagnostics, string id) =>
        diagnostics.ShouldNotContain(
            diagnostic => string.Equals(diagnostic.Id, id, StringComparison.Ordinal),
            $"Expected no {id}.");

    /// <summary>Asserts that exactly one diagnostic has the id and names the fragment in its invariant message.</summary>
    /// <param name="diagnostics">The reported diagnostics.</param>
    /// <param name="id">The expected diagnostic id.</param>
    /// <param name="messageFragment">The text the message must contain, compared ordinally.</param>
    public static void ShouldReportOnce(this IEnumerable<Diagnostic> diagnostics, string id, string messageFragment) =>
        diagnostics.Count(diagnostic => string.Equals(diagnostic.Id, id, StringComparison.Ordinal)
                && diagnostic.GetMessage(CultureInfo.InvariantCulture).Contains(messageFragment, StringComparison.Ordinal))
            .ShouldBe(1, $"Expected one {id} naming {messageFragment}.");
}
