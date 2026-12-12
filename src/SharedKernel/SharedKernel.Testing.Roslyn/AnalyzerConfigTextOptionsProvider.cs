using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace SharedKernel.Testing.Roslyn;

/// <summary>
/// Reads analyzer options the way the compiler does, from the text of an <c>.editorconfig</c> or a global analyzer config file.
/// A value that the file format cuts short, such as one with a <c>;</c> that starts a comment, reaches the analyzer cut short.
/// </summary>
public sealed class AnalyzerConfigTextOptionsProvider : AnalyzerConfigOptionsProvider
{
    private readonly AnalyzerConfigSet _configs;

    /// <summary>Parses the text of a config file that sits in the directory of the compiled files.</summary>
    /// <param name="text">The text of the config file.</param>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="text"/> is null.</exception>
    public AnalyzerConfigTextOptionsProvider(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        _configs = AnalyzerConfigSet.Create(new[] { AnalyzerConfig.Parse(text, Path.GetFullPath(".editorconfig")) });
    }

    /// <inheritdoc />
    public override AnalyzerConfigOptions GlobalOptions => new TestAnalyzerConfigOptions(_configs.GlobalConfigOptions.AnalyzerOptions);

    /// <summary>Writes the options to an <c>.editorconfig</c> section that covers every file, and reads them back from it.</summary>
    /// <param name="options">The option keys and values; null or empty for none.</param>
    /// <returns>The provider of the options as the compiler reads them.</returns>
    public static AnalyzerConfigTextOptionsProvider ForEveryFile(ImmutableDictionary<string, string>? options) =>
        new(string.Join('\n', (options ?? ImmutableDictionary<string, string>.Empty).Select(static option => $"{option.Key} = {option.Value}").Prepend("[*]")));

    /// <inheritdoc />
    public override AnalyzerConfigOptions GetOptions(SyntaxTree tree)
    {
        ArgumentNullException.ThrowIfNull(tree);
        return OptionsOf(tree.FilePath);
    }

    /// <inheritdoc />
    public override AnalyzerConfigOptions GetOptions(AdditionalText textFile)
    {
        ArgumentNullException.ThrowIfNull(textFile);
        return OptionsOf(textFile.Path);
    }

    private TestAnalyzerConfigOptions OptionsOf(string path) => new(_configs.GetOptionsForSourcePath(Path.GetFullPath(path)).AnalyzerOptions);
}
