using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace SharedKernel.Style.CodeFixes.Tests.Unit;

/// <summary>A one-document project and the method whose overload group the organizer is asked to arrange.</summary>
internal sealed class OverloadOrganizerScenario : IDisposable
{
    private readonly AdhocWorkspace _workspace;
    private readonly DocumentId _documentId;
    private readonly MethodDeclarationSyntax _targetMethod;

    private OverloadOrganizerScenario(AdhocWorkspace workspace, DocumentId documentId, MethodDeclarationSyntax targetMethod)
    {
        _workspace = workspace;
        _documentId = documentId;
        _targetMethod = targetMethod;
    }

    /// <summary>Targets the first method declared in the source.</summary>
    /// <param name="source">The source of the document.</param>
    /// <param name="assemblyName">The project and assembly name.</param>
    public static async Task<OverloadOrganizerScenario> TargetingFirstMethod(string source, string assemblyName) =>
        await Create(source, assemblyName, static methods => methods.First()).ConfigureAwait(false);

    /// <summary>Targets the only method of the source that matches.</summary>
    /// <param name="source">The source of the document.</param>
    /// <param name="assemblyName">The project and assembly name.</param>
    /// <param name="isTarget">Selects the method.</param>
    public static async Task<OverloadOrganizerScenario> TargetingOnly(string source, string assemblyName, Func<MethodDeclarationSyntax, bool> isTarget) =>
        await Create(source, assemblyName, methods => methods.Single(isTarget)).ConfigureAwait(false);

    /// <summary>Organizes the overload group of the target method under the name and returns the document text.</summary>
    /// <param name="updatedName">The new name of the method.</param>
    public async Task<string> Organize(string updatedName)
    {
        var solution = await StyleCodeFixProviderTestsHelpers.OrganizeOverloads(
            _workspace.CurrentSolution,
            _documentId,
            _targetMethod,
            updatedName,
            TestContext.Current.CancellationToken).ConfigureAwait(false);
        return await StyleCodeFixProviderTestsHelpers.ReadDocumentText(solution, _documentId).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public void Dispose() => _workspace.Dispose();

    private static async Task<OverloadOrganizerScenario> Create(
        string source,
        string assemblyName,
        Func<IEnumerable<MethodDeclarationSyntax>, MethodDeclarationSyntax> selectTarget)
    {
        var workspace = new AdhocWorkspace();
        var project = StyleCodeFixProviderTestsHelpers.CreateProject(workspace, source, out var documentId, assemblyName);
        var document = project.GetDocument(documentId) ?? throw new InvalidOperationException("The test document is missing.");
        var root = await document.GetSyntaxRootAsync(TestContext.Current.CancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("The test document has no syntax tree.");
        return new OverloadOrganizerScenario(workspace, documentId, selectTarget(root.DescendantNodes().OfType<MethodDeclarationSyntax>()));
    }
}
