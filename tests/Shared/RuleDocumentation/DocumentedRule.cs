using Microsoft.CodeAnalysis;

namespace SharedKernel.RuleDocumentation;

/// <summary>A diagnostic descriptor of the analyzer or source generator under test, as its README must present it.</summary>
/// <param name="Descriptor">The descriptor.</param>
internal sealed record DocumentedRule(DiagnosticDescriptor Descriptor)
{
    private const string SourceRoot = "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/";

    /// <summary>Gets the severity cell that the README table of the rule's package shows.</summary>
    public string SeverityCell => Descriptor.IsEnabledByDefault
        ? Descriptor.DefaultSeverity.ToString()
        : $"Disabled; opt-in {Descriptor.DefaultSeverity.ToString().ToLowerInvariant()}";

    /// <summary>Returns whether a severity cell of a README table states the rule's default: the severity, alone or before a qualifier after a semicolon.</summary>
    /// <param name="cell">The text of the severity cell.</param>
    public bool IsListedAs(string cell) =>
        string.Equals(cell, SeverityCell, StringComparison.Ordinal)
        || (Descriptor.IsEnabledByDefault && cell.StartsWith(SeverityCell + ";", StringComparison.Ordinal));

    /// <summary>Returns the README project that the help link names, or <see langword="null"/> when the link does not lead to the section named after the rule in a README under <c>src/SharedKernel</c>.</summary>
    public string? LinkedProject()
    {
        var link = Descriptor.HelpLinkUri;
        var suffix = "/README.md#" + Descriptor.Id.ToLowerInvariant();
        if (!link.StartsWith(SourceRoot, StringComparison.Ordinal) || !link.EndsWith(suffix, StringComparison.Ordinal))
        {
            return null;
        }

        var project = link[SourceRoot.Length..^suffix.Length];
        return project.Contains('/', StringComparison.Ordinal) ? null : project;
    }
}
