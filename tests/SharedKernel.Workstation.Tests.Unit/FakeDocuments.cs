using System.Runtime.Versioning;
using System.Text;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Returns synthetic documents as a caller that decrypts would, and keeps them, so that a test can look at their bytes afterwards.</summary>
[SupportedOSPlatform("linux")]
internal sealed class FakeDocuments
{
    private readonly List<ConvergeDocument> _given = [];

    /// <summary>Gets or sets what names the version of every document.</summary>
    public string Revision { get; set; } = "0123abcd";

    /// <summary>Gets or sets the document of <c>privateFiles</c>.</summary>
    public string PrivateFiles { get; set; } = $$"""{ "token": "{{ConvergeScenario.Secret}}" }""";

    /// <summary>Gets or sets the document of <c>sshClient</c>.</summary>
    public string SshClient { get; set; } =
        $$"""{ "version": 1, "hosts": [{ "alias": "example", "ed25519HostKeys": ["{{SshKeys.Ed25519(1)}}"], "hostName": "server.example.invalid" }] }""";

    /// <summary>Gets or sets the document of <c>authorizedKeys</c>.</summary>
    public string AuthorizedKeys { get; set; } =
        $$"""{ "version": 1, "device": "example-desk", "authorizedKeys": ["ssh-ed25519 {{SshKeys.Ed25519(2)}} example"] }""";

    /// <summary>Gets or sets the document of <c>gitCredentials</c>.</summary>
    public string GitCredentials { get; set; } = $$"""{ "token": "{{ConvergeScenario.Secret}}" }""";

    /// <summary>Gets or sets whether even an apply gets no content.</summary>
    public bool IsLocked { get; set; }

    /// <summary>Gets the sections that were asked for in each read.</summary>
    public List<string[]> Reads { get; } = [];

    /// <summary>Gets the decrypted bytes that a run got.</summary>
    public IEnumerable<byte[]> Contents => _given.Select(static document => document.Content).OfType<byte[]>();

    /// <summary>Creates a host whose sections take these documents.</summary>
    public ConvergeScenario Host(params string[] sections) => new([.. sections, ConvergeScenario.Documents]) { ReadDocuments = Read };

    /// <summary>Returns the documents of the declared sections.</summary>
    public Task<ConvergeDocuments> Read(DocumentsDeclaration declaration, bool apply, CancellationToken cancellationToken)
    {
        (string Name, DocumentDeclaration? Declared)[] sections =
        [
            ("privateFiles", declaration.PrivateFiles),
            ("sshClient", declaration.SshClient),
            ("authorizedKeys", declaration.AuthorizedKeys),
            ("gitCredentials", declaration.GitCredentials),
        ];
        Reads.Add([.. sections.Where(static section => section.Declared is not null).Select(static section => section.Name)]);
        return Task.FromResult(new ConvergeDocuments
        {
            PrivateFiles = Document(declaration.PrivateFiles, PrivateFiles, apply),
            SshClient = Document(declaration.SshClient, SshClient, apply),
            AuthorizedKeys = Document(declaration.AuthorizedKeys, AuthorizedKeys, apply),
            GitCredentials = Document(declaration.GitCredentials, GitCredentials, apply),
        });
    }

    private ConvergeDocument? Document(DocumentDeclaration? declared, string content, bool apply)
    {
        if (declared is null)
        {
            return null;
        }

        var document = apply && !IsLocked ? new ConvergeDocument(Revision, Encoding.UTF8.GetBytes(content)) : new ConvergeDocument(Revision);
        _given.Add(document);
        return document;
    }
}
