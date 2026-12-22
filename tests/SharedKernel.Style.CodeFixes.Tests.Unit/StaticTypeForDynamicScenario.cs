extern alias styleanalyzers;

using StyleAnalyzer = styleanalyzers::SharedKernel.Style.Analyzers.StyleAnalyzer;

namespace SharedKernel.Style.CodeFixes.Tests.Unit;

/// <summary>Builds workspaces and collects code actions for <see cref="StaticTypeForDynamicCodeFixTests"/>.</summary>
internal static class StaticTypeForDynamicScenario
{
    private const string DiagnosticId = "SKSTYLE027";

    /// <summary>Creates a workspace whose async method runs the statements beside overloaded helpers.</summary>
    /// <param name="statements">The statements under test.</param>
    public static CodeFixWorkspace Create(string statements) => CodeFixWorkspace.Create($$"""
        public class Animal { }
        public sealed class Dog : Animal { }
        public sealed class Item { }
        public sealed class Box(int value) { public int Value { get; } = value; }
        public sealed class Consumer
        {
            public async Task Run()
            {
                {{statements}}
            }

            private static void Write(int value) { }
            private static void Write(string value) { }
            private static void Write(object value) { }
            private static void Write(Animal value) { }
            private static void Write(Dog value) { }
            private static void Single(object value) { }
            private static int Twice(int value) => value * 2;
            private static Task Wait(int value) => Task.Delay(0);
            private static void Increment(ref dynamic value) { }
            private static string Upper(int value) => value.ToString();
            private static Animal Base() => new Dog();
            private static string Name() => "tour";
            private static Item Create() => new();
        }
        """);

    /// <summary>Returns the code actions for the first SKSTYLE027 diagnostic in the document.</summary>
    /// <param name="workspace">The workspace to analyze.</param>
    public static async Task<IReadOnlyList<Microsoft.CodeAnalysis.CodeActions.CodeAction>> Actions(CodeFixWorkspace workspace)
    {
        var analyzerDiagnostics = await workspace.GetAnalyzerDiagnostics(new StyleAnalyzer());
        var diagnostic = analyzerDiagnostics
            .Where(static item => item.Id == DiagnosticId)
            .OrderBy(static item => item.Location.SourceSpan.Start)
            .First();
        return await workspace.GetCodeActions(new StyleCodeFixProvider(), diagnostic);
    }
}
