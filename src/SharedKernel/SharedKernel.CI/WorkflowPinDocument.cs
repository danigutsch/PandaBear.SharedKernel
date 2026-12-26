using System.Text;
using System.Text.RegularExpressions;
using SharedKernel.InputNormalization;
using SharedKernel.IO;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace SharedKernel.CI;

/// <summary>One file under check: its path for the problem lines, its text lines for trailing comments, and the shared problem list.</summary>
internal sealed partial class WorkflowPinDocument(string path, HashSet<string> read, List<WorkflowPinProblem> problems)
{
    private const string MergeKey = "<<";
    private const int MaxBytes = 1024 * 1024;
    private const int MaxDepth = 64;
    private const int MaxEvents = 100_000;

    /// <summary>Gets the root-relative path of the file.</summary>
    public string Path => path;

    /// <summary>Gets the root-relative paths of every file that the check reads.</summary>
    public HashSet<string> Read => read;

    /// <summary>Gets the rule for the actions of a file under <c>.github</c>, or <see langword="null"/> when the job images and Forgejo actions are checked.</summary>
    public GitHubActionRule? GitHub { get; init; }

    /// <summary>Gets the text lines of the file, for the comment that trails a reference.</summary>
    public string[] Lines { get; private set; } = [];

    /// <summary>Adds a problem at the line where <paramref name="node"/> starts.</summary>
    public void Report(YamlNode node, string message) => Report((int)node.Start.Line, message);

    /// <summary>Adds a problem at <paramref name="line"/>.</summary>
    public void Report(int line, string message) => problems.Add(new WorkflowPinProblem(ControlCharacters.Escape(path), line, message));

    /// <summary>
    /// Finds a key that is written out in <paramref name="mapping"/>. A key that differs from <paramref name="name"/>
    /// only in case is reported, because a runner that ignores case would read a field this check does not. A key
    /// with a tag is reported, because it stands beside an untagged key of the same name without being a duplicate.
    /// </summary>
    public (YamlNode Key, YamlNode Value)? Field(YamlMappingNode mapping, string name)
    {
        (YamlNode Key, YamlNode Value)? found = null;
        foreach (var (key, value) in mapping.Children)
        {
            if (key is not YamlScalarNode { Value: { } text } || !text.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!key.Tag.IsEmpty)
            {
                Report(key, $"The key '{ControlCharacters.Escape(text)}' carries a tag, so it cannot be checked.");
            }
            else if (text.Equals(name, StringComparison.Ordinal))
            {
                found = (key, value);
            }
            else
            {
                Report(key, $"The key '{ControlCharacters.Escape(text)}' differs from '{name}' only in case, so it cannot be checked.");
            }
        }

        return found;
    }

    /// <summary>Reports <paramref name="image"/> as no literal image.</summary>
    public void ReportImage(YamlScalarNode image) =>
        Report(image, $"'{ControlCharacters.Escape(image.Value ?? string.Empty)}' is not the literal {WorkflowPins.ImageForm}.");

    /// <summary>Reports a merge key, whose fields the representation graph does not apply and this check would not see.</summary>
    public void RefuseMergeKey(YamlMappingNode mapping)
    {
        if (Field(mapping, MergeKey) is { } merge)
        {
            Report(merge.Key, "A merge key supplies fields that cannot be checked; write them out.");
        }
    }

    /// <summary>
    /// Reads <paramref name="file"/> as one YAML mapping. A link, a file over 1 MiB, a file with other line breaks than LF
    /// and CRLF, a file that nests too deep and a file that is not one mapping are reported and not returned.
    /// </summary>
    /// <param name="file">The absolute path of the file.</param>
    /// <param name="action">Whether the file is an action file and not a workflow file.</param>
    /// <param name="ct">Cancels the read.</param>
    public async Task<YamlMappingNode?> Load(string file, bool action, CancellationToken ct)
    {
        if (await ReadText(file, ct).ConfigureAwait(false) is not { } text)
        {
            return null;
        }

        YamlStream yaml = [];
        try
        {
            // WHY: The representation graph is built recursively, so nesting and size are bounded before it is built.
            if (!IsWithinBounds(text))
            {
                Report(1, $"The file nests deeper than {MaxDepth} levels or holds more than {MaxEvents} YAML events.");
                return null;
            }

            using var reader = new StringReader(text);
            yaml.Load(reader);
        }
        catch (YamlException exception)
        {
            Report((int)exception.Start.Line, "The file is not valid YAML: " + ControlCharacters.Escape(exception.Message));
            return null;
        }

        if (yaml.Documents is not [{ RootNode: YamlMappingNode top }])
        {
            Report(1, action ? "The action is not one YAML mapping, so no pin was checked." : "The workflow has no jobs mapping, so no pin was checked.");
            return null;
        }

        Lines = text.Split('\n');
        RefuseMergeKey(top);
        return top;
    }

    private async Task<string?> ReadText(string file, CancellationToken ct)
    {
        if (new FileInfo(file).LinkTarget is not null)
        {
            Report(1, "The file is a link, so it cannot be checked.");
            return null;
        }

        if (await BoundedReader.ReadFile(file, MaxBytes, ct).ConfigureAwait(false) is not { } content)
        {
            Report(1, "The file exceeds the 1 MiB size limit.");
            return null;
        }

        var text = Encoding.UTF8.GetString(content);
        if (OtherLineBreak().IsMatch(text))
        {
            Report(1, "The file has line breaks other than LF and CRLF, so its lines cannot be told apart.");
            return null;
        }

        return text;
    }

    private static bool IsWithinBounds(string text)
    {
        using var preflight = new StringReader(text);
        var parser = new Parser(preflight);
        var depth = 0;
        var events = 0;
        while (parser.MoveNext())
        {
            depth += parser.Current!.NestingIncrease;
            if (depth > MaxDepth || ++events > MaxEvents)
            {
                return false;
            }
        }

        return true;
    }

    // YAML also breaks lines at a lone CR, NEL, LS and PS; this check tells lines apart at LF only.
    [GeneratedRegex(@"\r(?!\n)|[\u0085\u2028\u2029]", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex OtherLineBreak();
}
