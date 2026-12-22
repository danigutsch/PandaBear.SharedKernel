extern alias styleanalyzers;

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;

namespace SharedKernel.Style.CodeFixes.Tests.Unit;

/// <summary>Builds workspaces for SKSTYLE035 code fix tests and applies the fix.</summary>
internal static class AwaitMemberAccessFixScenario
{
    /// <summary>Returns the fixes offered for the first await in the source.</summary>
    /// <param name="statements">The statements of an async method.</param>
    public static async Task<ImmutableArray<CodeAction>> GetActions(string statements)
    {
        var (workspace, diagnostic) = await Create(statements);
        return [.. await workspace.GetCodeActions(new StyleCodeFixProvider(), diagnostic)];
    }

    /// <summary>Applies the single fix, checks that the result compiles without errors, and returns the document text.</summary>
    /// <param name="statements">The statements of an async method.</param>
    public static async Task<string> Fix(string statements)
    {
        var (workspace, diagnostic) = await Create(statements);
        var actions = await workspace.GetCodeActions(new StyleCodeFixProvider(), diagnostic);
        await workspace.ApplyCodeAction(actions.ShouldHaveSingleItem());
        var compilerDiagnostics = await workspace.GetCompilationDiagnostics();
        compilerDiagnostics.Where(static candidate => candidate.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
        return await workspace.GetDocumentText();
    }

    private static async Task<(CodeFixWorkspace Workspace, Diagnostic Diagnostic)> Create(string statements)
    {
        var workspace = CodeFixWorkspace.Create($$"""
            class C
            {
                bool Flag => true;

                System.Threading.Tasks.Task<string> Read() => System.Threading.Tasks.Task.FromResult("a");

                System.Threading.Tasks.Task<string> ReadSigners(string path) => Read();

                System.Threading.Tasks.Task<string> LoadItemAsync() => Read();

                System.Threading.Tasks.Task<string> GetNamespace() => Read();

                System.Threading.Tasks.Task<string> GetAsync() => Read();

                System.Threading.Tasks.Task<string> Reads() => Read();

                System.Threading.Tasks.Task<string> Item => Read();

                async System.Threading.Tasks.Task M()
                {
                    {{statements}}
                }
            }
            """);
        var diagnostic = await workspace.CreateDocumentDiagnostic("SKSTYLE035", "await");
        return (workspace, diagnostic);
    }
}
