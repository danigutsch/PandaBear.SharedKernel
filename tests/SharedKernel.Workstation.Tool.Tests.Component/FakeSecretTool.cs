using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>
/// A keyring in memory that answers as <c>secret-tool</c> 0.21 does: <c>search</c> prints the item and its secret on standard output and
/// the attributes on standard error, and <c>store</c> takes the secret from standard input.
/// </summary>
internal sealed class FakeSecretTool
{
    private readonly List<(Dictionary<string, string> Attributes, string Label, byte[] Secret)> _items = [];

    /// <summary>Gets the runs of the program, with what each got.</summary>
    public List<FakeSecretToolRun> Runs { get; } = [];

    /// <summary>Gets the labels of the kept items.</summary>
    public string[] Labels => [.. _items.Select(static item => item.Label)];

    /// <summary>Gets the kept secrets as text.</summary>
    public string[] Secrets => [.. _items.Select(static item => Encoding.UTF8.GetString(item.Secret))];

    /// <summary>Gets the attributes of the kept items, as <c>name=value</c> in the order of the names.</summary>
    public string[] Attributes =>
        [.. _items.Select(static item => string.Join(' ', item.Attributes.OrderBy(static pair => pair.Key, StringComparer.Ordinal).Select(static pair => $"{pair.Key}={pair.Value}")))];

    /// <summary>Runs the program.</summary>
    public Task<CapturedProcessOutput> Run(ProcessStartInfo startInfo, ReadOnlyMemory<byte> input, CancellationToken cancellationToken)
    {
        string[] arguments = [.. startInfo.ArgumentList];
        Runs.Add(new FakeSecretToolRun(startInfo.FileName, arguments, new Dictionary<string, string?>(startInfo.Environment), input.ToArray()));
        string[] values = [.. arguments.Skip(1).Where(static argument => !argument.StartsWith("--", StringComparison.Ordinal))];
        var attributes = values.Chunk(2).ToDictionary(static pair => pair[0], static pair => pair[1]);
        return Task.FromResult(arguments[0] switch
        {
            "store" => Store(attributes, arguments.Single(static argument => argument.StartsWith("--label=", StringComparison.Ordinal))["--label=".Length..], input.ToArray()),
            "search" => Search(attributes, arguments.Contains("--all")),
            "clear" => new CapturedProcessOutput(_items.RemoveAll(item => Matches(item.Attributes, attributes)) > 0 ? 0 : 1, Array.Empty<byte>(), string.Empty),
            _ => new CapturedProcessOutput(2, Array.Empty<byte>(), "usage: secret-tool store --label='label' attribute value ...\n"),
        });
    }

    private CapturedProcessOutput Store(Dictionary<string, string> attributes, string label, byte[] secret)
    {
        _items.RemoveAll(item => item.Attributes.Count == attributes.Count && Matches(item.Attributes, attributes));
        _items.Add((attributes, label, secret));
        return new CapturedProcessOutput(0, Array.Empty<byte>(), string.Empty);
    }

    private CapturedProcessOutput Search(Dictionary<string, string> attributes, bool all)
    {
        using MemoryStream output = new();
        StringBuilder error = new();
        var number = 0;
        foreach (var (found, label, secret) in _items.Where(item => Matches(item.Attributes, attributes)).Take(all ? int.MaxValue : 1))
        {
            output.Write(Encoding.UTF8.GetBytes(string.Create(CultureInfo.InvariantCulture, $"[/{++number}]\nlabel = {label}\nsecret = ")));
            output.Write(secret);
            output.Write("\ncreated = 2026-01-02 03:04:05\nmodified = 2026-01-02 03:04:05\nschema = org.freedesktop.Secret.Generic\n"u8);
            foreach (var (name, value) in found)
            {
                error.Append(CultureInfo.InvariantCulture, $"attribute.{name} = {value}\n");
            }
        }

        return new CapturedProcessOutput(0, output.ToArray(), error.ToString());
    }

    private static bool Matches(Dictionary<string, string> item, Dictionary<string, string> wanted) =>
        wanted.All(pair => item.TryGetValue(pair.Key, out var value) && value == pair.Value);
}
