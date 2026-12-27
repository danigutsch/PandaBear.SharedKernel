using System.Runtime.Versioning;
using System.Text;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>A decrypted document with obviously disposable values, and a home directory that gets them.</summary>
internal sealed class PrivateScenario : IDisposable
{
    /// <summary>The delivered value.</summary>
    public const string Secret = "disposable-value-7f3a";

    /// <summary>The file that records a delivery.</summary>
    public const string Receipt = ".local/state/example/receipt.json";

    /// <summary>The revision of the document.</summary>
    public const string Revision = "revision-1";

    /// <summary>The file with the raw value.</summary>
    public static readonly PrivateFile Raw = new(".config/example/token", "raw", "service.token");

    private readonly List<PrivateDocument> _documents = [];

    /// <summary>Gets the home directory.</summary>
    public HomeScenario Home { get; init; } = new();

    /// <summary>Returns a document whose <c>service.token</c> is a value.</summary>
    public static string Document(string token) => $$"""{ "service": { "token": "{{token}}", "port": 8443 }, "git": { "name": "Example \"One\" \\", "email": "one@example.invalid" } }""";

    /// <summary>Creates the declaration.</summary>
    public static PrivateFilesDeclaration Declaration(params PrivateFile[] files) => new(Receipt, files);

    /// <summary>Creates the step for a document with the secret.</summary>
    public PrivateFilesStep Step(params PrivateFile[] files) => Step(Document(Secret), Revision, files);

    /// <summary>Creates the step.</summary>
    public PrivateFilesStep Step(string document, string? revision, params PrivateFile[] files) =>
        new(Declaration(files), Parse(document), Home.Home, revision);

    /// <summary>Creates a step that checks open files, as it does on Windows, with the permissions of Linux.</summary>
    [SupportedOSPlatform("linux")]
    public PrivateFilesStep CheckingStep(PrivateFile file) =>
        new(Declaration(file), Parse(Document(Secret)), Home.Home, Revision) { Access = new LinuxEngineFileAccess() };

    /// <summary>Reads a document that lives as long as the scenario.</summary>
    public PrivateDocument Parse(string json)
    {
        var document = PrivateDocument.Parse(Encoding.UTF8.GetBytes(json));
        _documents.Add(document);
        return document;
    }

    /// <summary>Reports whether the last delivery covers a revision and files.</summary>
    public async Task<bool> IsDelivered(string revision, params PrivateFile[] files) =>
        await PrivateFilesStep.IsDelivered(Declaration(files), Home.Home, revision, TestContext.Current.CancellationToken);

    /// <summary>Writes other content into a file, keeps the time of its last write, and ends when the kernel shows the change.</summary>
    [UnsupportedOSPlatform("windows")]
    public static async Task RewriteWithOldTime(string path, string content)
    {
        var written = File.GetLastWriteTimeUtc(path);
        var before = IO.UnixFileStatus.ReadPath(path).ChangeTime;

        // WHY: The clock of the file system can stand still for a few milliseconds.
        for (var start = Environment.TickCount64; IO.UnixFileStatus.ReadPath(path).ChangeTime == before && Environment.TickCount64 - start < 2000;)
        {
            await File.WriteAllTextAsync(path, content, TestContext.Current.CancellationToken);
            File.SetLastWriteTimeUtc(path, written);
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _documents.ForEach(static document => document.Dispose());
        Home.Dispose();
    }
}
