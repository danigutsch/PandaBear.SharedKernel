using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using SharedHarness = SharedKernel.Testing.Roslyn.GeneratorTestHarness;

namespace SharedKernel.Domain.SourceGenerator.Tests.Unit;

/// <summary>Runs one tracked driver across a single syntax-tree replacement and checks its generated output.</summary>
internal static class DomainGeneratorIncrementalBehaviorTestSupport
{
    private const string DomainUsing = "using SharedKernel.Domain;\n";

    /// <summary>Runs the generator before and after an edit, keeping an optional second tree unchanged.</summary>
    /// <param name="generator">The generator under test.</param>
    /// <param name="originalSource">The original source of the tree to edit.</param>
    /// <param name="updatedSource">The updated source of the edited tree.</param>
    /// <param name="stableSource">The optional source of a separate unchanged tree.</param>
    /// <returns>Tracked results for both runs.</returns>
    internal static (GeneratorDriverRunResult Before, GeneratorDriverRunResult After) RunAcrossEdit(
        IIncrementalGenerator generator,
        string originalSource,
        string updatedSource,
        string? stableSource = null)
    {
        var runs = RunAcrossEdits(generator, originalSource, [updatedSource], stableSource);
        return (runs[0], runs[1]);
    }

    /// <summary>Runs the same generator driver through consecutive replacements of one syntax tree.</summary>
    /// <param name="generator">The generator under test.</param>
    /// <param name="originalSource">The first source of the tree to edit.</param>
    /// <param name="updatedSources">The successive replacements for the edited tree.</param>
    /// <param name="stableSource">The optional source of a separate unchanged tree.</param>
    /// <returns>The initial and successive tracked results in order.</returns>
    internal static IReadOnlyList<GeneratorDriverRunResult> RunAcrossEdits(
        IIncrementalGenerator generator,
        string originalSource,
        IReadOnlyList<string> updatedSources,
        string? stableSource = null)
    {
        var compilation = GeneratorTestHarness.CreateCompilation(originalSource);
        var changingTree = compilation.SyntaxTrees.ShouldHaveSingleItem();
        var options = (CSharpParseOptions)changingTree.Options;
        var ct = TestContext.Current.CancellationToken;
        if (stableSource is not null)
        {
            compilation = compilation.AddSyntaxTrees(
                CSharpSyntaxTree.ParseText(DomainUsing + stableSource, options, "StableModel.cs", cancellationToken: ct));
        }

        var driver = SharedHarness.CreateDriver([generator], options, trackIncrementalGeneratorSteps: true)
            .RunGenerators(compilation, ct);
        List<GeneratorDriverRunResult> runs = [driver.GetRunResult()];
        foreach (var updatedSource in updatedSources)
        {
            var updatedTree = CSharpSyntaxTree.ParseText(DomainUsing + updatedSource, options, changingTree.FilePath, cancellationToken: ct);
            compilation = compilation.ReplaceSyntaxTree(changingTree, updatedTree);
            changingTree = updatedTree;
            driver = driver.RunGenerators(compilation, ct);
            runs.Add(driver.GetRunResult());
        }

        return runs;
    }

    /// <summary>Asserts that only the edited model requires new source output.</summary>
    /// <param name="before">The original generator run.</param>
    /// <param name="after">The run after the model edit.</param>
    /// <param name="changedHint">The generated file for the edited model.</param>
    /// <param name="stableHint">The generated file for the unchanged model.</param>
    internal static void AssertIndependentOutputs(
        GeneratorDriverRunResult before,
        GeneratorDriverRunResult after,
        string changedHint,
        string stableHint)
    {
        before.Diagnostics.ShouldBeEmpty("Both original model declarations are supported.");
        after.Diagnostics.ShouldBeEmpty("An edit to a supported identity type remains valid.");
        GeneratorTestHarness.GetGeneratedSource(after, changedHint)
            .ShouldNotBe(GeneratorTestHarness.GetGeneratedSource(before, changedHint), userMessage: "The edit changes one model's generated text.");
        GeneratorTestHarness.GetGeneratedSource(after, stableHint)
            .ShouldBe(GeneratorTestHarness.GetGeneratedSource(before, stableHint), userMessage: "The untouched model retains its generated text.");

        var reasons = SourceOutputReasons(after);
        reasons.Length.ShouldBe(2, "Each model should have its own tracked source output.");
        reasons.ShouldContain(IncrementalStepRunReason.Modified, "The edited model's source output should be regenerated.");
        reasons.ShouldContain(
            static reason => reason is IncrementalStepRunReason.Cached or IncrementalStepRunReason.Unchanged,
            "The unedited model's source output should be reused.");
    }

    /// <summary>Returns the recorded reasons for source-output results, where Roslyn observes emission.</summary>
    /// <param name="result">The tracked results from one run of a single generator.</param>
    /// <returns>The source output run reasons.</returns>
    internal static IncrementalStepRunReason[] SourceOutputReasons(GeneratorDriverRunResult result) =>
        [.. result.Results.ShouldHaveSingleItem().TrackedOutputSteps.Values
            .SelectMany(static steps => steps)
            .SelectMany(static step => step.Outputs)
            .Select(static output => output.Reason)];
}
