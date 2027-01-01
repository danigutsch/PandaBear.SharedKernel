using System.Globalization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;

namespace SharedKernel.Style.Analyzers;

/// <summary>Holds the cognitive complexity target and allowances that a project shares with the code metrics gate.</summary>
internal sealed class ComplexityLimits
{
    private const string FileKindOption = "build_metadata.AdditionalFiles.SharedKernelCodeMetrics";
    private const string AbsentOption = "build_property.SharedKernelCodeMetricsAbsent";
    private const string TargetsKind = "targets";
    private const string AllowancesKind = "allowances";
    private const string Metric = "cognitiveComplexity";

    private readonly Dictionary<(string Symbol, string? File), decimal> allowances = [];

    /// <summary>Gets the largest accepted score of a routine without an allowance, or null when no target file sets it.</summary>
    public decimal? Target { get; private set; }

    /// <summary>Returns whether the build states that this checkout lacks the files with the limits, so no score can be judged.</summary>
    /// <param name="options">The options of the compilation.</param>
    public static bool AreAbsent(AnalyzerOptions options) =>
        options.AnalyzerConfigOptionsProvider.GlobalOptions.TryGetValue(AbsentOption, out var absent)
        && string.Equals(absent, "true", StringComparison.OrdinalIgnoreCase);

    /// <summary>Reads the additional files that the build marks as metric targets or allowances.</summary>
    /// <param name="options">The options and additional files of the compilation.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The limits of the files.</returns>
    /// <exception cref="FormatException">A file is not valid.</exception>
    public static ComplexityLimits Read(AnalyzerOptions options, CancellationToken cancellationToken)
    {
        var limits = new ComplexityLimits();
        foreach (var file in options.AdditionalFiles)
        {
            if (!options.AnalyzerConfigOptionsProvider.GetOptions(file).TryGetValue(FileKindOption, out var kind) || kind.Length == 0)
            {
                continue;
            }

            try
            {
                limits.Add(kind, Load(file, cancellationToken));
            }
            catch (Exception exception) when (exception is XmlException or FormatException or OverflowException)
            {
                throw new FormatException($"'{Path.GetFileName(file.Path)}': {exception.Message}", exception);
            }
        }

        return limits;
    }

    /// <summary>Finds the recorded score of a routine.</summary>
    /// <param name="routine">The declared routine.</param>
    /// <param name="path">The path of the source file that declares it.</param>
    /// <returns>The accepted score, or null without an allowance.</returns>
    public decimal? AllowanceFor(IMethodSymbol routine, string path)
    {
        if (allowances.Count == 0)
        {
            return null;
        }

        var name = RoutineName.Of(routine);
        if (!IsFileLocal(routine))
        {
            return allowances.TryGetValue((name, null), out var allowance) ? allowance : null;
        }

        var source = "/" + path.Replace('\\', '/');
        return allowances.Where(entry => entry.Key.Symbol == name && entry.Key.File is { } file
                && source.EndsWith("/" + file, StringComparison.Ordinal))
            .Select(static entry => (decimal?)entry.Value)
            .FirstOrDefault();
    }

    private static XElement Load(AdditionalText file, CancellationToken cancellationToken)
    {
        var text = file.GetText(cancellationToken) ?? throw new FormatException("The file could not be read.");

        // WHY: The framework reads JSON as XML without a package, which an analyzer would have to ship to every compiler host.
        using var reader = JsonReaderWriterFactory.CreateJsonReader(Encoding.UTF8.GetBytes(text.ToString()), XmlDictionaryReaderQuotas.Max);
        return XElement.Load(reader);
    }

    private static bool IsFileLocal(IMethodSymbol routine)
    {
        for (var type = routine.ContainingType; type is not null; type = type.ContainingType)
        {
            if (type.IsFileLocal)
            {
                return true;
            }
        }

        return false;
    }

    private void Add(string kind, XElement content)
    {
        switch (kind)
        {
            case TargetsKind:
                Target = content.Element(Metric)?.Element("max") is { } max ? Number(max) : Target;
                break;
            case AllowancesKind:
                AddAllowances(content);
                break;
            default:
                throw new FormatException($"Unknown kind '{kind}'; use '{TargetsKind}' or '{AllowancesKind}'.");
        }
    }

    private void AddAllowances(XElement content)
    {
        foreach (var row in content.Elements())
        {
            if (Value(row, "metric") != Metric)
            {
                continue;
            }

            var key = (Value(row, "symbol"), row.Element("file")?.Value);
            if (allowances.ContainsKey(key))
            {
                throw new FormatException($"Repeated allowance for '{key.Item1}'.");
            }

            allowances.Add(key, Number(row.Element("actual") ?? throw new FormatException($"No 'actual' for '{key.Item1}'.")));
        }
    }

    private static string Value(XElement row, string name) =>
        row.Element(name)?.Value is { Length: > 0 } value ? value : throw new FormatException($"An allowance has no '{name}'.");

    private static decimal Number(XElement element) => decimal.Parse(element.Value, NumberStyles.Float, CultureInfo.InvariantCulture);
}
