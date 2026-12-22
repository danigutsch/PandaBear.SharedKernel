using System.Diagnostics;
using System.Text;
using SharedKernel.DocumentRendering.Pdf;
using SharedKernel.Processes;

namespace SharedKernel.DocumentRendering.Tests;

/// <summary>Answers the normalizer's qpdf commands from a script and records each command; it checks none of them.</summary>
internal sealed class ScriptedQpdf
{
    private const string UpdateOption = "--update-from-json=";
    private readonly Queue<byte[]> _replies;
    private readonly List<QpdfCall> _calls = [];

    private ScriptedQpdf(IEnumerable<byte[]> replies)
    {
        _replies = new Queue<byte[]>(replies);
    }

    /// <summary>The commands issued so far, in order.</summary>
    public IReadOnlyList<QpdfCall> Calls => _calls;

    /// <summary>Creates a script whose commands answer with the given JSON replies, in order.</summary>
    /// <param name="json">The JSON reply of each command.</param>
    public static ScriptedQpdf ReplyingWith(params string[] json) =>
        new(json.Select(static reply => Encoding.UTF8.GetBytes(reply)));

    /// <summary>Creates a script that answers the inspection commands with JSON and the final rewrite with a PDF.</summary>
    /// <param name="rewritten">The PDF that the rewrite command returns.</param>
    /// <param name="inspections">The JSON reply of each inspection command, in order.</param>
    public static ScriptedQpdf RewritingTo(byte[] rewritten, params string[] inspections) =>
        new([.. inspections.Select(static reply => Encoding.UTF8.GetBytes(reply)), rewritten]);

    /// <summary>Normalizes a PDF with the plain tagged-document rewrite.</summary>
    /// <param name="pdf">The generated PDF.</param>
    /// <param name="documentDate">The date written into the document.</param>
    /// <param name="ct">The cancellation token.</param>
    public async Task<ReadOnlyMemory<byte>> Normalize(ReadOnlyMemory<byte> pdf, DateTimeOffset documentDate, CancellationToken ct) =>
        await Normalizer().Normalize(pdf, documentDate, ct);

    /// <summary>Normalizes a PDF with the numbered-page rewrite.</summary>
    /// <param name="pdf">The generated PDF.</param>
    /// <param name="documentDate">The date written into the document.</param>
    /// <param name="ct">The cancellation token.</param>
    public async Task<ReadOnlyMemory<byte>> NormalizeNumbered(ReadOnlyMemory<byte> pdf, DateTimeOffset documentDate, CancellationToken ct) =>
        await Normalizer().NormalizeNumbered(pdf, documentDate, ct);

    /// <summary>Asserts that every scripted reply was used.</summary>
    /// <param name="because">The case the script belongs to.</param>
    public void ShouldHaveUsedEveryReply(string because) => _replies.ShouldBeEmpty(because);

    /// <summary>Asserts that no command asked qpdf to rewrite the PDF.</summary>
    /// <param name="because">The case the script belongs to.</param>
    public void ShouldHaveStoppedBeforeRewriting(string because) =>
        _calls.Any(static call => call.Update is not null).ShouldBeFalse($"{because} must stop before qpdf rewrites the PDF.");

    /// <summary>Asserts that the scratch directory of the last command no longer exists.</summary>
    public void ShouldHaveRemovedItsScratchDirectory() =>
        Directory.Exists(_calls.LastOrDefault()?.WorkingDirectory).ShouldBeFalse();

    private QpdfDocumentNormalizer Normalizer() => new(
        Path.Combine(Path.GetTempPath(), "qualified-qpdf"), 4_096, TimeSpan.FromSeconds(10), Run);

    private async Task<CapturedProcessOutput> Run(ProcessStartInfo command, int outputLimit, CancellationToken ct)
    {
        var update = command.ArgumentList.SingleOrDefault(static argument => argument.StartsWith(UpdateOption, StringComparison.Ordinal));
        var files = new Dictionary<string, string>(StringComparer.Ordinal);
        string? updateText = null;
        if (update is not null)
        {
            updateText = await File.ReadAllTextAsync(update[UpdateOption.Length..], ct);
            foreach (var file in Directory.EnumerateFiles(command.WorkingDirectory))
            {
                files[Path.GetFileName(file)] = await File.ReadAllTextAsync(file, ct);
            }
        }

        _calls.Add(new QpdfCall([.. command.ArgumentList], outputLimit, command.WorkingDirectory, updateText, files));
        return new CapturedProcessOutput(0, _replies.Dequeue(), string.Empty);
    }
}
