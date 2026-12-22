using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;
using SharedKernel.Testing.Roslyn;

namespace SharedKernel.Mediator.CodeFixes.Tests.Unit;

/// <summary>A workspace with one reported diagnostic, ready for the mediator code fix provider.</summary>
internal sealed class CodeFixScenario
{
    private readonly CodeFixWorkspace _workspace;
    private readonly Diagnostic _diagnostic;
    private readonly MediatorCodeFixProvider _provider = new();

    private CodeFixScenario(CodeFixWorkspace workspace, Diagnostic diagnostic)
    {
        _workspace = workspace;
        _diagnostic = diagnostic;
    }

    /// <summary>The generator reports a request without a handler.</summary>
    /// <param name="workspace">The workspace that holds the request.</param>
    public static async Task<CodeFixScenario> MissingHandler(CodeFixWorkspace workspace) =>
        await ReportedByGenerator(workspace, MediatorDiagnosticIds.MissingHandler).ConfigureAwait(false);

    /// <summary>The generator reports a handler with an invalid signature.</summary>
    /// <param name="workspace">The workspace that holds the handler.</param>
    public static async Task<CodeFixScenario> InvalidHandlerSignature(CodeFixWorkspace workspace) =>
        await ReportedByGenerator(workspace, MediatorDiagnosticIds.InvalidHandlerSignature).ConfigureAwait(false);

    /// <summary>The compiler rejects the request argument of a send call (CS1503).</summary>
    /// <param name="workspace">The workspace that holds the call.</param>
    /// <param name="marker">The rejected argument.</param>
    public static async Task<CodeFixScenario> InvalidRequestArgument(CodeFixWorkspace workspace, string marker) =>
        await Reported(workspace, "CS1503", marker).ConfigureAwait(false);

    /// <summary>The compiler reports a call that omits a required argument (CS7036).</summary>
    /// <param name="workspace">The workspace that holds the call.</param>
    /// <param name="marker">The incomplete call.</param>
    public static async Task<CodeFixScenario> MissingArgument(CodeFixWorkspace workspace, string marker) =>
        await Reported(workspace, "CS7036", marker).ConfigureAwait(false);

    /// <summary>A module type that the host cannot register is reported in <c>Module.cs</c> of a two-project workspace.</summary>
    /// <param name="workspace">The two-project workspace.</param>
    /// <param name="marker">The inaccessible type.</param>
    public static async Task<CodeFixScenario> InaccessibleRegistrationType(CodeFixWorkspace workspace, string marker) =>
        new(workspace, await workspace.CreateDocumentDiagnostic(
            MediatorDiagnosticIds.InaccessibleRegistrationType,
            "Module.cs",
            marker,
            ImmutableDictionary<string, string?>.Empty.Add("PrimaryAssemblyName", "SharedKernel.Mediator.CodeFixes.Tests.Unit.Primary")).ConfigureAwait(false));

    /// <summary>A module without the assembly marker is reported in <c>Module.cs</c> of a two-project workspace.</summary>
    /// <param name="workspace">The two-project workspace.</param>
    /// <param name="marker">The reported text of the module.</param>
    public static async Task<CodeFixScenario> MissingModuleMarker(CodeFixWorkspace workspace, string marker) =>
        new(workspace, await workspace.CreateDocumentDiagnostic(MediatorDiagnosticIds.MissingModuleMarker, "Module.cs", marker).ConfigureAwait(false));

    /// <summary>The diagnostic with the given identifier is reported on the marker in <c>Test0.cs</c>.</summary>
    /// <param name="workspace">The workspace.</param>
    /// <param name="diagnosticId">The reported identifier.</param>
    /// <param name="marker">The reported text.</param>
    public static async Task<CodeFixScenario> Reported(CodeFixWorkspace workspace, string diagnosticId, string marker) =>
        new(workspace, await workspace.CreateDocumentDiagnostic(diagnosticId, "Test0.cs", marker).ConfigureAwait(false));

    /// <summary>Returns the code actions the provider offers for the diagnostic.</summary>
    public async Task<IReadOnlyList<CodeAction>> GetCodeActions() =>
        await _workspace.GetCodeActions(_provider, _diagnostic).ConfigureAwait(false);

    /// <summary>Applies the only offered fix.</summary>
    /// <exception cref="InvalidOperationException">The provider does not offer exactly one fix.</exception>
    public async Task<AppliedFix> ApplyOnlyFix()
    {
        var actions = await GetCodeActions().ConfigureAwait(false);
        return await Apply(actions.Single()).ConfigureAwait(false);
    }

    /// <summary>Applies the offered fix with the given title.</summary>
    /// <param name="title">The exact title of the fix.</param>
    /// <exception cref="InvalidOperationException">The provider does not offer exactly one fix with that title.</exception>
    public async Task<AppliedFix> ApplyFix(string title)
    {
        var actions = await GetCodeActions().ConfigureAwait(false);
        return await Apply(actions.Single(action => string.Equals(action.Title, title, StringComparison.Ordinal))).ConfigureAwait(false);
    }

    private static async Task<CodeFixScenario> ReportedByGenerator(CodeFixWorkspace workspace, string diagnosticId) =>
        new(workspace, await workspace.GetSingleGeneratorDiagnostic(diagnosticId).ConfigureAwait(false));

    private async Task<AppliedFix> Apply(CodeAction action)
    {
        await _workspace.ApplyCodeAction(action).ConfigureAwait(false);
        return await AppliedFix.Read(_workspace).ConfigureAwait(false);
    }
}
