using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeFixes;
using SharedKernel.CodeFixes;
using SharedKernel.Style.Analyzers;

namespace SharedKernel.Style.CodeFixes;

/// <summary>
/// Provides repository style code fixes, including placeholders that intentionally require manual completion.
/// </summary>
[ExportCodeFixProvider(LanguageNames.CSharp, Name = nameof(StyleCodeFixProvider))]
public sealed class StyleCodeFixProvider : CodeFixProvider
{
    private static readonly AllowListedFixAll FixAll = new(
        [
            StyleDiagnosticIds.AsyncSuffix,
            StyleDiagnosticIds.GuardedResultProjection,
            StyleDiagnosticIds.ElidedAwait,
            StyleDiagnosticIds.InternalMemberOfInternalType,
            StyleDiagnosticIds.SuppressionLiteral,
        ],
        new Dictionary<string, FixAllProvider>(StringComparer.Ordinal)
        {
            [StyleDiagnosticIds.SuppressionLiteral] = new UseSuppressionConstantCodeFix(),
        });

    private static readonly Dictionary<string, Func<CodeFixContext, Diagnostic, Task>> Fixes = new(StringComparer.Ordinal)
    {
        [StyleDiagnosticIds.DirectCurrentTime] = UseTimeProviderCodeFix.Register,
        [StyleDiagnosticIds.AsyncSuffix] = RemoveAsyncSuffixCodeFix.Register,
        [StyleDiagnosticIds.CancellationTokenParameterName] = RenameCancellationTokenParameterCodeFix.Register,
        [StyleDiagnosticIds.CancellationTokenDefaultValue] = RemoveCancellationTokenDefaultValueCodeFix.Register,
        [StyleDiagnosticIds.GenericTypeNameSuffix] = RenameGenericTypeCodeFix.Register,
        [StyleDiagnosticIds.BroadOperationCanceledExceptionFilter] = UseShouldHandleAsFailureCodeFix.Register,
        [StyleDiagnosticIds.DomainEventSuffix] = RenameDomainEventTypeCodeFix.Register,
        [StyleDiagnosticIds.IntegrationEventSuffix] = RenameIntegrationEventTypeCodeFix.Register,
        [StyleDiagnosticIds.CaseInsensitiveJsonContext] = CaseInsensitiveJsonContextCodeFix.Register,
        [StyleDiagnosticIds.FileNameMismatch] = RenameFileToTypeNameCodeFix.Register,
        [StyleDiagnosticIds.SuccessOnlyResultMethod] = SuccessOnlyResultMethodCodeFix.Register,
        [StyleDiagnosticIds.GuardedResultProjection] = GuardedResultProjectionCodeFix.Register,
        [StyleDiagnosticIds.ElidedAwait] = AwaitReturnedTaskCodeFix.Register,
        [StyleDiagnosticIds.UnrestoredPragma] = RegisterUnrestoredPragmaFixes,
        [StyleDiagnosticIds.DynamicType] = StaticTypeForDynamicCodeFix.Register,
        [StyleDiagnosticIds.DelayWithoutTimeProvider] = PassTimeProviderCodeFix.Register,
        [StyleDiagnosticIds.InternalMemberOfInternalType] = DeclarePublicCodeFix.Register,
        [StyleDiagnosticIds.SuppressionLiteral] = UseSuppressionConstantCodeFix.Register,
        [StyleDiagnosticIds.AwaitMemberAccess] = NameAwaitedResultCodeFix.Register,
    };

    /// <inheritdoc />
    public override ImmutableArray<string> FixableDiagnosticIds =>
        [
            StyleDiagnosticIds.AsyncSuffix,
            StyleDiagnosticIds.CancellationTokenParameterName,
            StyleDiagnosticIds.CancellationTokenDefaultValue,
            StyleDiagnosticIds.GenericTypeNameSuffix,
            StyleDiagnosticIds.BroadOperationCanceledExceptionFilter,
            StyleDiagnosticIds.DomainEventSuffix,
            StyleDiagnosticIds.IntegrationEventSuffix,
            StyleDiagnosticIds.SuccessOnlyResultMethod,
            StyleDiagnosticIds.DirectCurrentTime,
            StyleDiagnosticIds.CaseInsensitiveJsonContext,
            StyleDiagnosticIds.FileNameMismatch,
            StyleDiagnosticIds.GuardedResultProjection,
            StyleDiagnosticIds.ElidedAwait,
            StyleDiagnosticIds.UnrestoredPragma,
            StyleDiagnosticIds.DynamicType,
            StyleDiagnosticIds.DelayWithoutTimeProvider,
            StyleDiagnosticIds.InternalMemberOfInternalType,
            StyleDiagnosticIds.SuppressionLiteral,
            StyleDiagnosticIds.AwaitMemberAccess
        ];

    /// <inheritdoc />
    public override FixAllProvider GetFixAllProvider()
    {
        return FixAll;
    }

    /// <inheritdoc />
    public override async Task RegisterCodeFixesAsync(CodeFixContext context)
    {
        foreach (var diagnostic in context.Diagnostics)
        {
            if (Fixes.TryGetValue(diagnostic.Id, out var register))
            {
                await register(context, diagnostic).ConfigureAwait(false);
            }
        }
    }

    private static async Task RegisterUnrestoredPragmaFixes(CodeFixContext context, Diagnostic diagnostic)
    {
        await RestoreDisabledWarningCodeFix.Register(context, diagnostic).ConfigureAwait(false);
        await PragmaToSuppressMessageCodeFix.Register(context, diagnostic).ConfigureAwait(false);
    }
}
