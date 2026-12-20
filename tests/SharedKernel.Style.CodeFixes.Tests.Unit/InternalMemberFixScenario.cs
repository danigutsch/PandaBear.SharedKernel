extern alias styleanalyzers;

using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CodeActions;

namespace SharedKernel.Style.CodeFixes.Tests.Unit;

/// <summary>Builds workspaces for SKSTYLE032 code fix tests and applies the fix.</summary>
internal static class InternalMemberFixScenario
{
    /// <summary>Returns the fixes offered for the one internal member of an internal class.</summary>
    /// <param name="member">The member declaration under test.</param>
    /// <param name="contract">An interface the class implements, or empty.</param>
    public static async Task<ImmutableArray<CodeAction>> GetActions(string member, string contract = "")
    {
        var (workspace, diagnostic) = await Create(member, contract);
        return [.. await workspace.GetCodeActions(new StyleCodeFixProvider(), diagnostic)];
    }

    /// <summary>Applies the single fix, checks that the result compiles without errors, and returns the document text.</summary>
    /// <param name="member">The member declaration under test.</param>
    public static async Task<string> Fix(string member)
    {
        var (workspace, diagnostic) = await Create(member, string.Empty);
        var actions = await workspace.GetCodeActions(new StyleCodeFixProvider(), diagnostic);
        await workspace.ApplyCodeAction(actions.ShouldHaveSingleItem());
        var compilerDiagnostics = await workspace.GetCompilationDiagnostics();
        compilerDiagnostics.Where(static candidate => candidate.Severity == DiagnosticSeverity.Error).ShouldBeEmpty();
        return await workspace.GetDocumentText();
    }

    private static async Task<(CodeFixWorkspace Workspace, Diagnostic Diagnostic)> Create(string member, string contract)
    {
        var workspace = CodeFixWorkspace.Create($$"""
            {{contract}}
            internal class C{{(contract.Length > 0 ? " : IExtra" : "")}}
            {
                {{member}}
            }
            """);
        var diagnostic = await workspace.CreateDocumentDiagnostic("SKSTYLE032", "internal " + (member.Contains("set;", StringComparison.Ordinal) ? "set" : member.Split("internal ")[1].Split(' ')[0]));
        return (workspace, diagnostic);
    }
}
