using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using SharedKernel.CodeFixes;
using SharedKernel.Domain.Analyzers;

namespace SharedKernel.Domain.CodeFixes;

/// <summary>
/// Provides safe SharedKernel domain-model encapsulation code fixes.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(DomainCodeFixProvider))]
public sealed class DomainCodeFixProvider : CodeFixProvider
{
    private static readonly AllowListedFixAll FixAll = new([DomainDiagnosticIds.NonPrivateSetter]);

    /// <inheritdoc />
    public override ImmutableArray<string> FixableDiagnosticIds =>
        [
            DomainDiagnosticIds.NonPrivateSetter,
            DomainDiagnosticIds.ErrorClassSuffix
        ];

    /// <inheritdoc />
    public override FixAllProvider? GetFixAllProvider()
    {
        return FixAll;
    }

    /// <inheritdoc />
    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        foreach (var diagnostic in context.Diagnostics)
        {
            if (diagnostic.Id == DomainDiagnosticIds.NonPrivateSetter)
            {
                await MakeSetterPrivateCodeFix.Register(context, diagnostic).ConfigureAwait(false);
            }
            else if (diagnostic.Id == DomainDiagnosticIds.ErrorClassSuffix)
            {
                await RenameErrorClassCodeFix.Register(context, diagnostic).ConfigureAwait(false);
            }
        }
    }
}
