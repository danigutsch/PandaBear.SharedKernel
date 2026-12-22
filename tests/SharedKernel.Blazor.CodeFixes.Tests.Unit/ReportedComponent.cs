using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using SharedKernel.Blazor.Analyzers;
using SharedKernel.Testing.Roslyn;

namespace SharedKernel.Blazor.CodeFixes.Tests.Unit;

/// <summary>A component source in a workspace, with the diagnostic a code fix is asked about.</summary>
internal sealed class ReportedComponent
{
    private readonly Diagnostic _diagnostic;

    private ReportedComponent(CodeFixWorkspace workspace, Diagnostic diagnostic)
    {
        Workspace = workspace;
        _diagnostic = diagnostic;
    }

    /// <summary>Gets the workspace that holds the component.</summary>
    public CodeFixWorkspace Workspace { get; }

    /// <summary>Reports the unguarded busy flag where the component sets <c>_saving</c>.</summary>
    /// <param name="source">The component source.</param>
    /// <returns>The reported component.</returns>
    public static async Task<ReportedComponent> UnguardedBusyFlag(string source) =>
        await Report(source, BlazorDiagnosticIds.UnguardedBusyFlag, "_saving = true");

    /// <summary>Reports the long-lived service that the component injects.</summary>
    /// <param name="source">The component source.</param>
    /// <param name="injected">The text of the injection.</param>
    /// <returns>The reported component.</returns>
    public static async Task<ReportedComponent> LongLivedService(string source, string injected = "ISender") =>
        await Report(source, BlazorDiagnosticIds.LongLivedScopeService, injected);

    /// <summary>Asks the Blazor code fix provider for the actions on the diagnostic.</summary>
    /// <returns>The offered actions.</returns>
    public async Task<IReadOnlyList<CodeAction>> GetFixes() =>
        [.. await Workspace.GetCodeActions(new BlazorCodeFixProvider(), _diagnostic)];

    private static async Task<ReportedComponent> Report(string source, string id, string at)
    {
        var workspace = CodeFixWorkspace.Create(source);
        return new ReportedComponent(workspace, await workspace.CreateDocumentDiagnostic(id, at));
    }
}
