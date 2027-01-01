using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using SharedKernel.IO;

namespace SharedKernel.CodeMetrics.Tool;

/// <summary>Reads the <c>generated_code</c> setting that marks project files as the output of a tool, such as migrations.</summary>
/// <param name="configurations">The paths of the <c>.editorconfig</c> and global configuration files that the compiler receives.</param>
internal sealed class GeneratedCodeSetting(ImmutableArray<string> configurations)
{
    private readonly AnalyzerConfigSet _options =
        AnalyzerConfigSet.Create(configurations.Select(static path => AnalyzerConfig.Parse(BoundedReader.ReadAllText(path, BoundedReader.TextFileLimit), path)).ToArray());

    /// <summary>Returns true when the setting is <c>true</c> for a file.</summary>
    /// <param name="path">The absolute path of the file.</param>
    /// <returns>True for a file that is marked as generated.</returns>
    public bool Marks(string path) =>
        _options.GetOptionsForSourcePath(path).AnalyzerOptions.TryGetValue("generated_code", out var value)
        && bool.TryParse(value, out var isGenerated) && isGenerated;
}
