using System.Globalization;
using SharedKernel.ConfigurationFiles;

namespace SharedKernel.Forge;

/// <summary>Reads the <see cref="TrainPolicy"/> of a repository from <c>.config/sharedkernel-forge.json</c>.</summary>
public static class TrainPolicyFile
{
    /// <summary>The path of the file, relative to the root of the repository.</summary>
    public const string RelativePath = ".config/sharedkernel-forge.json";

    private const int MaxBatchSize = 32;
    private const int MaxBatchWaitSeconds = 24 * 60 * 60;

    /// <summary>Reads and checks the file.</summary>
    /// <param name="root">The root of the repository.</param>
    /// <param name="cancellationToken">The token that cancels the reading.</param>
    /// <returns>The policy.</returns>
    /// <exception cref="ArgumentException"><paramref name="root"/> is blank.</exception>
    /// <exception cref="InvalidDataException">The file holds a value outside the rules; the message names the file and the property.</exception>
    /// <exception cref="InvalidOperationException">The file does not exist, or is not valid JSON of the format, such as with an unknown or a missing property.</exception>
    /// <exception cref="IOException">The file cannot be read.</exception>
    public static async Task<TrainPolicy> Read(string root, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(root);
        var document = await JsonConfigurationFile.Read(root, RelativePath, TrainPolicyJsonContext.Default.TrainPolicyDocument, cancellationToken).ConfigureAwait(false);
        return Check(document);
    }

    /// <summary>Checks a document and converts it.</summary>
    /// <exception cref="InvalidDataException">A value is outside the rules.</exception>
    internal static TrainPolicy Check(TrainPolicyDocument document)
    {
        if (document.Version != 1)
        {
            throw Invalid("version", "must be 1");
        }

        var candidateStyle = Style(document.CandidateMergeStyle, "candidateMergeStyle");
        return new TrainPolicy(
            Name(document.Remote, "remote"),
            Name(document.Trunk, "trunk"),
            Name(document.CandidatePrefix, "candidatePrefix"),
            document.BatchSize is >= 1 and <= MaxBatchSize ? document.BatchSize : throw Invalid("batchSize", string.Create(CultureInfo.InvariantCulture, $"must be from 1 to {MaxBatchSize}")),
            document.BatchWaitSeconds is >= 0 and <= MaxBatchWaitSeconds
                ? TimeSpan.FromSeconds(document.BatchWaitSeconds)
                : throw Invalid("batchWaitSeconds", string.Create(CultureInfo.InvariantCulture, $"must be from 0 to {MaxBatchWaitSeconds}")),
            [.. document.FirstTypes.Select(static type => type.Length > 0 && type.All(char.IsAsciiLetterLower) ? type : throw Invalid("firstTypes", "holds only lowercase ASCII words"))],
            Style(document.MergeStyle, "mergeStyle"),
            candidateStyle == MergeStyle.Squash ? throw Invalid("candidateMergeStyle", "must be merge or fast-forward-only, because a squash drops the commits that mark the members as landed") : candidateStyle,
            document.RequireUpToDate,
            document.AcceptBranchless);
    }

    // A name becomes an argument of git and part of a reference, so it holds only what a branch or remote name needs.
    private static string Name(string value, string property) =>
        value.Length is > 0 and <= 200
        && value[0] is not ('-' or '/' or '.')
        && value.All(static character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_' or '.' or '/')
        && !value.Contains("..", StringComparison.Ordinal)
        && !value.Contains("//", StringComparison.Ordinal)
            ? value
            : throw Invalid(property, "must be ASCII letters, digits, '-', '_', '.' and '/', must not start with '-', '/' or '.', and must not hold '..' or '//'");

    private static MergeStyle Style(string value, string property) => value switch
    {
        "merge" => MergeStyle.Merge,
        "squash" => MergeStyle.Squash,
        "fast-forward-only" => MergeStyle.FastForwardOnly,
        _ => throw Invalid(property, "must be merge, squash or fast-forward-only"),
    };

    private static InvalidDataException Invalid(string property, string rule) => new($"{RelativePath}: $.{property} {rule}.");
}
