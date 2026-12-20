using System.Collections.Immutable;
using Microsoft.CodeAnalysis.CodeActions;
using Microsoft.CodeAnalysis.CodeFixes;

namespace SharedKernel.CodeFixes;

/// <summary>
/// Restricts Fix All to the diagnostics that are proven safe to fix in bulk, which it applies with the batch fixer; with none, it
/// offers no Fix All at all. The code-fix packages link this one source file and each passes its own list.
/// </summary>
/// <param name="diagnosticIds">The diagnostics that Fix All may fix.</param>
/// <param name="ownProviders">The providers that replace the batch fixer, by the equivalence key of their code action.</param>
internal sealed class AllowListedFixAll(
    ImmutableArray<string> diagnosticIds,
    IReadOnlyDictionary<string, FixAllProvider>? ownProviders = null) : FixAllProvider
{
    private static readonly FixAllProvider BatchFixer = WellKnownFixAllProviders.BatchFixer;

    /// <inheritdoc />
    public override IEnumerable<string> GetSupportedFixAllDiagnosticIds(CodeFixProvider originalCodeFixProvider)
    {
        if (originalCodeFixProvider is null)
        {
            throw new ArgumentNullException(nameof(originalCodeFixProvider));
        }

        return diagnosticIds;
    }

    /// <inheritdoc />
    public override IEnumerable<FixAllScope> GetSupportedFixAllScopes()
    {
        return diagnosticIds.IsEmpty ? [] : BatchFixer.GetSupportedFixAllScopes();
    }

    /// <inheritdoc />
    public override async Task<CodeAction?> GetFixAsync(FixAllContext fixAllContext)
    {
        if (diagnosticIds.IsEmpty)
        {
            return null;
        }

        var provider = ownProviders is not null
            && fixAllContext.CodeActionEquivalenceKey is { } key
            && ownProviders.TryGetValue(key, out var own)
                ? own
                : BatchFixer;
        return await provider.GetFixAsync(fixAllContext).ConfigureAwait(false);
    }
}
