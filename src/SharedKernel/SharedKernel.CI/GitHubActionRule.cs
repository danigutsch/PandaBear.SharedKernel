using System.Text.RegularExpressions;
using SharedKernel.InputNormalization;
using YamlDotNet.RepresentationModel;

namespace SharedKernel.CI;

/// <summary>
/// The rule for a <c>uses:</c> reference under <c>.github</c>: a full commit SHA that the action pin manifest approves,
/// with the approved version as its trailing comment, or a local reference to a file that the check read.
/// </summary>
internal sealed partial class GitHubActionRule(ActionPinManifest manifest)
{
    private const string Actions = ".github/actions/";
    private const string Workflows = ".github/workflows/";
    private const string Checkout = "actions/checkout";

    private readonly Dictionary<string, ActionPin> _approved = manifest.Actions.ToDictionary(static pin => pin.Repository, StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _firstParty = new(manifest.FirstParty, StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _checkoutPaths = new(manifest.CheckoutPaths, StringComparer.Ordinal);

    /// <summary>Reports <paramref name="action"/> when it is not pinned as the manifest approves.</summary>
    /// <param name="document">The file under check, which receives the problem.</param>
    /// <param name="action">The value of the <c>uses</c> key.</param>
    /// <param name="step">The step that <paramref name="action"/> belongs to, or <see langword="null"/> for the reference of a job.</param>
    /// <param name="earlier">The steps before this occurrence of <paramref name="step"/>, or <see langword="null"/> for the reference of a job.</param>
    public void Verify(WorkflowPinDocument document, YamlNode action, YamlMappingNode? step, IReadOnlyList<YamlMappingNode>? earlier)
    {
        var value = (action as YamlScalarNode)?.Value ?? string.Empty;
        var message = value.StartsWith("./", StringComparison.Ordinal)
            ? IsKnownLocal(document, value[2..], step, earlier) ? null : $"'{ControlCharacters.Escape(value)}' is a local reference to no action or workflow file that this check read."
            : Check(ControlCharacters.Escape(value), TrailingComment(document, action));
        if (message is not null)
        {
            document.Report(action, message);
        }
    }

    /// <summary>
    /// Checks whether a local reference names a file whose pins this check verified: for a step the action file of the
    /// named directory, for a job the named workflow file. A step may also name an action below a checkout directory.
    /// </summary>
    private bool IsKnownLocal(WorkflowPinDocument document, string target, YamlMappingNode? step, IReadOnlyList<YamlMappingNode>? earlier)
    {
        if (step is null || earlier is null)
        {
            return target.StartsWith(Workflows, StringComparison.Ordinal) && document.Read.Contains(target);
        }

        return (target.StartsWith(Actions, StringComparison.Ordinal)
                && (document.Read.Contains(target + "/action.yml") || document.Read.Contains(target + "/action.yaml"))
                && !earlier.Any(checkout => IsCheckout(document, checkout) && Replaces(document, checkout, target)))
            || (ActionPinManifest.IsPlainPath(target) && IsBelowCheckout(document, target, step, earlier));
    }

    /// <summary>
    /// Checks whether a checkout step can put other content where <paramref name="target"/> lies in this repository:
    /// it fills a directory that touches it, a directory that is not known, or the workspace root with another
    /// repository.
    /// </summary>
    private static bool Replaces(WorkflowPinDocument document, YamlMappingNode checkout, string target)
    {
        if (CheckoutPath(document, checkout) is { } path)
        {
            return Touches(path, target);
        }

        return document.Field(checkout, "with") is { } with
            && (with.Value is not YamlMappingNode fields
                || HasMergeKey(fields)
                || document.Field(fields, "path") is not null
                || document.Field(fields, "repository") is not null);
    }

    /// <summary>
    /// Checks whether the step has a condition that can let it run after an earlier step failed, which is any that
    /// calls a status function, or one that is no scalar and so cannot be read.
    /// </summary>
    private static bool RunsAfterFailure(WorkflowPinDocument document, YamlMappingNode step) =>
        document.Field(step, "if") is { } condition
        && (condition.Value is not YamlScalarNode { Value: { } text } || StatusFunction().IsMatch(text));

    /// <summary>
    /// Checks whether the last checkout among <paramref name="earlier"/> that touches the directory of
    /// <paramref name="target"/> fills a directory that the manifest lists and that <paramref name="target"/> lies
    /// below. Checkout replaces the content of its directory, so the action is then a file of the other repository
    /// and not of this checkout. That checkout must run whenever the step does: it has no condition, or the same one,
    /// and it may not continue on error.
    /// </summary>
    private bool IsBelowCheckout(WorkflowPinDocument document, string target, YamlMappingNode step, IReadOnlyList<YamlMappingNode> earlier)
    {
        var last = earlier.LastOrDefault(checkout => IsCheckout(document, checkout) && Touches(CheckoutPath(document, checkout), target));
        return last is not null
            && CheckoutPath(document, last) is { } path
            && _checkoutPaths.Contains(path)
            && target.StartsWith(path + "/", StringComparison.Ordinal)
            && document.Field(last, "continue-on-error") is null
            && !RunsAfterFailure(document, step)
            && (document.Field(last, "if") is not { } condition
                || (condition.Value is YamlScalarNode { Value: { } own } && document.Field(step, "if") is { Value: YamlScalarNode { Value: { } other } } && string.Equals(own, other, StringComparison.Ordinal)));
    }

    /// <summary>
    /// Checks whether a checkout to <paramref name="path"/> can change what <paramref name="target"/> names: the two
    /// are the same directory or one lies below the other. A checkout without a literal plain path counts, because it
    /// fills the workspace root or a directory that is not known. Case and trailing dots are ignored, because some
    /// file systems do so.
    /// </summary>
    private static bool Touches(string? path, string target)
    {
        if (path is null)
        {
            return true;
        }

        var (first, second) = (Folded(path) + "/", Folded(target) + "/");
        return first.StartsWith(second, StringComparison.Ordinal) || second.StartsWith(first, StringComparison.Ordinal);
    }

    private static string Folded(string path) =>
        string.Join('/', path.Split('/').Select(static segment => segment.TrimEnd('.').ToUpperInvariant()));

    private static bool HasMergeKey(YamlMappingNode mapping) =>
        mapping.Children.Keys.Any(static key => key is YamlScalarNode { Value: "<<" });

    private static bool IsCheckout(WorkflowPinDocument document, YamlMappingNode step) =>
        document.Field(step, "uses") is { Value: YamlScalarNode { Value: { } uses } }
        && (uses.StartsWith(Checkout + "@", StringComparison.OrdinalIgnoreCase) || uses.StartsWith(Checkout + "/", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Returns the literal plain directory that the checkout step fills, or <see langword="null"/> when it names none
    /// or takes a field through a merge key.
    /// </summary>
    private static string? CheckoutPath(WorkflowPinDocument document, YamlMappingNode step) =>
        document.Field(step, "with") is { Value: YamlMappingNode with }
        && !HasMergeKey(with)
        && document.Field(with, "path") is { Value: YamlScalarNode { Value: { } path } }
        && ActionPinManifest.IsPlainPath(path)
            ? path
            : null;

    private string? Check(string reference, string comment)
    {
        if (reference.StartsWith("docker://", StringComparison.OrdinalIgnoreCase))
        {
            return $"'{reference}' is a container reference, which the manifest cannot approve.";
        }

        var at = reference.LastIndexOf('@', StringComparison.Ordinal);
        var name = at < 0 ? reference : reference[..at];
        var pinned = at < 0 ? string.Empty : reference[(at + 1)..];
        if (!ActionPinManifest.IsFullCommitSha(pinned))
        {
            return $"'{name}' must pin a full 40-character lowercase commit SHA, not '{pinned}'.";
        }

        var segments = name.Split('/');
        var repository = segments.Length >= 2 ? segments[0] + "/" + segments[1] : name;
        if (_firstParty.Contains(repository))
        {
            return null;
        }

        if (!_approved.TryGetValue(repository, out var pin))
        {
            return $"'{repository}' is not in the action pin manifest.";
        }

        if (!string.Equals(pinned, pin.Sha, StringComparison.Ordinal))
        {
            return $"'{repository}' pins {pinned} but the manifest approves {pin.Sha} ({pin.Version}).";
        }

        return string.Equals(comment, pin.Version, StringComparison.Ordinal)
            ? null
            : $"'{repository}' needs the trailing comment '# {pin.Version}'.";
    }

    /// <summary>
    /// Returns the comment that follows the reference on its line, or nothing when the reference ends on a later line
    /// or other text stands between the two.
    /// </summary>
    private static string TrailingComment(WorkflowPinDocument document, YamlNode action)
    {
        var index = (int)action.End.Line - 1;
        var line = action.Start.Line == action.End.Line && index < document.Lines.Length ? document.Lines[index] : string.Empty;
        return Comment().Match(line, Math.Min(line.Length, Math.Max(0, (int)action.End.Column - 1))).Groups["comment"].Value;
    }

    [GeneratedRegex(@"\b(?:always|failure|cancelled|success)\s*\(", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, matchTimeoutMilliseconds: 1000)]
    private static partial Regex StatusFunction();

    [GeneratedRegex(@"\G['""]?\s+#\s*(?<comment>.*?)\s*\z", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Comment();
}
