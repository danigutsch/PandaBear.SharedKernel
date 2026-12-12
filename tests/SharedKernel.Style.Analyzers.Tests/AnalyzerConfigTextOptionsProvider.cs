using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using SharedKernel.Testing.Roslyn;

namespace SharedKernel.Style.Analyzers.Tests;

/// <summary>
/// Reads options the way the compiler does, from the text of an <c>.editorconfig</c> or a global analyzer config file, so a
/// value that the file format cuts short, such as one with a <c>;</c> that starts a comment, reaches the analyzer cut short.
/// </summary>
/// <param name="text">The text of the config file, which sits in the directory of the compiled files.</param>
internal sealed class AnalyzerConfigTextOptionsProvider(string text) : AnalyzerConfigOptionsProvider
{
    private readonly AnalyzerConfigSet _configs = AnalyzerConfigSet.Create(new[] { AnalyzerConfig.Parse(text, Path.GetFullPath(".editorconfig")) });

    /// <inheritdoc />
    public override AnalyzerConfigOptions GlobalOptions => new TestAnalyzerConfigOptions(_configs.GlobalConfigOptions.AnalyzerOptions);

    /// <inheritdoc />
    public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => OptionsOf(tree.FilePath);

    /// <inheritdoc />
    public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => OptionsOf(textFile.Path);

    private TestAnalyzerConfigOptions OptionsOf(string path) => new(_configs.GetOptionsForSourcePath(Path.GetFullPath(path)).AnalyzerOptions);
}
