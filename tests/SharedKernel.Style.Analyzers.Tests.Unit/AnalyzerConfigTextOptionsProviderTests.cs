using System.Collections.Immutable;
using Microsoft.CodeAnalysis.CSharp;
using SharedKernel.Testing.Roslyn;

namespace SharedKernel.Style.Analyzers.Tests.Unit;

/// <summary>Covers analyzer options read through the config file parser of the compiler.</summary>
public sealed class AnalyzerConfigTextOptionsProviderTests
{
    private const string Key = "sample_list";

    [Fact]
    public void A_semicolon_starts_a_comment_and_cuts_the_value_short()
    {
        // Arrange
        var tree = CSharpSyntaxTree.ParseText("", path: "Sample.cs", cancellationToken: TestContext.Current.CancellationToken);
        var provider = AnalyzerConfigTextOptionsProvider.ForEveryFile(
            ImmutableDictionary<string, string>.Empty.Add(Key, "first;second").Add("sample_commas", "first, second"));

        // Act
        var options = provider.GetOptions(tree);

        // Assert
        options.TryGetValue(Key, out var cut).ShouldBeTrue();
        cut.ShouldBe("first");
        options.TryGetValue("sample_commas", out var whole).ShouldBeTrue();
        whole.ShouldBe("first, second");
    }

    [Fact]
    public void A_section_applies_only_to_the_files_it_names()
    {
        // Arrange
        var provider = new AnalyzerConfigTextOptionsProvider($"[*.txt]\n{Key} = text");
        var tree = CSharpSyntaxTree.ParseText("", path: "Sample.cs", cancellationToken: TestContext.Current.CancellationToken);

        // Act
        var found = provider.GetOptions(new TestAdditionalText("Sample.txt", "")).TryGetValue(Key, out var value);
        var foundInCode = provider.GetOptions(tree).TryGetValue(Key, out _);

        // Assert
        found.ShouldBeTrue();
        value.ShouldBe("text");
        foundInCode.ShouldBeFalse();
    }

    [Fact]
    public void A_global_config_supplies_global_options()
    {
        // Arrange
        var provider = new AnalyzerConfigTextOptionsProvider($"is_global = true\n{Key} = everywhere");

        // Act
        var found = provider.GlobalOptions.TryGetValue(Key, out var value);

        // Assert
        found.ShouldBeTrue();
        value.ShouldBe("everywhere");
    }

    [Fact]
    public void No_options_leave_every_file_without_values()
    {
        // Arrange
        var provider = AnalyzerConfigTextOptionsProvider.ForEveryFile(null);
        var tree = CSharpSyntaxTree.ParseText("", path: "Sample.cs", cancellationToken: TestContext.Current.CancellationToken);

        // Act
        var found = provider.GetOptions(tree).TryGetValue(Key, out _);

        // Assert
        found.ShouldBeFalse();
    }
}
