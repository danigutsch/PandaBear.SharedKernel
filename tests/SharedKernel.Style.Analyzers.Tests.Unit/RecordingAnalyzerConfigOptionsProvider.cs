using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using SharedKernel.Testing.Roslyn;

namespace SharedKernel.Style.Analyzers.Tests.Unit;

/// <summary>An empty analyzer config options provider that records whether an analyzer asked it for options.</summary>
internal sealed class RecordingAnalyzerConfigOptionsProvider : AnalyzerConfigOptionsProvider
{
    private int _reads;

    /// <summary>Gets a value indicating whether any options were requested.</summary>
    public bool WasRead => Volatile.Read(ref _reads) > 0;

    /// <inheritdoc />
    public override AnalyzerConfigOptions GlobalOptions => Record();

    /// <inheritdoc />
    public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => Record();

    /// <inheritdoc />
    public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => Record();

    private TestAnalyzerConfigOptions Record()
    {
        Interlocked.Increment(ref _reads);
        return TestAnalyzerConfigOptions.Empty;
    }
}
