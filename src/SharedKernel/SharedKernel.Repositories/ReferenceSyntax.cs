namespace SharedKernel.Repositories;

/// <summary>
/// The syntax of a file whose lines <see cref="IssueReferenceRules"/> checks, which decides the values that only look
/// like issue references.
/// </summary>
internal enum ReferenceSyntax
{
    /// <summary>Any text: prose, code, configuration, and markup.</summary>
    Text,

    /// <summary>A style sheet, where a hexadecimal color in a declaration value is never a reference.</summary>
    Css,
}
