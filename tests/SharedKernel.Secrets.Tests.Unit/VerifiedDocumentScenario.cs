namespace SharedKernel.Secrets.Tests.Unit;

/// <summary>A temporary repository whose rule for <c>secrets/</c> requires given recipients, with one encrypted JSON document, removed on disposal.</summary>
internal sealed class VerifiedDocumentScenario : IDisposable
{
    /// <summary>The document that every starting state writes.</summary>
    public const string Document = "secrets/service.sops.json";

    /// <summary>The YAML document that <see cref="WithYaml"/> adds.</summary>
    public const string YamlDocument = "secrets/service.sops.yaml";

    /// <summary>The mode with which only the owner can use a file or a directory.</summary>
    public const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    private readonly TemporaryDirectory directory = new();

    private VerifiedDocumentScenario(string[] ruled, string content)
    {
        Root = IO.FilePaths.ResolveLinks(directory.Path);
        Write(".config/sharedkernel-secrets.json", Configuration(ruled));
        Write(Document, content);
    }

    /// <summary>Gets the repository root, without a symbolic link in it.</summary>
    public string Root { get; }

    /// <summary>A rule for two recipients and a document encrypted to exactly them.</summary>
    public static VerifiedDocumentScenario Exact() => Holding(TestRecipients.First, TestRecipients.Second);

    /// <summary>The state of <see cref="Exact"/> with rules and a document that only their owner can change, whatever the umask is.</summary>
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public static VerifiedDocumentScenario OnlyForOwner()
    {
        var scenario = Exact();
        foreach (var path in new[] { string.Empty, ".config", SecretsConfigurationFile.RelativePath, "secrets", Document })
        {
            File.SetUnixFileMode(scenario.PathOf(path), OwnerOnly);
        }

        return scenario;
    }

    /// <summary>Creates a repository like <see cref="OnlyForOwner"/> that also has the configuration of the vault.</summary>
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public static async Task<VerifiedDocumentScenario> WithVault(string json)
    {
        var repository = OnlyForOwner();
        var file = repository.PathOf(VaultConfiguration.RelativePath);
        await File.WriteAllTextAsync(file, json, TestContext.Current.CancellationToken);
        File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        return repository;
    }

    /// <summary>A rule for the first two test recipients and a document encrypted to <paramref name="recipients"/>.</summary>
    public static VerifiedDocumentScenario Holding(params string[] recipients) =>
        new([TestRecipients.First, TestRecipients.Second], SopsSamples.Json(recipients));

    /// <summary>A rule for two recipients and a YAML document encrypted to <paramref name="recipients"/>.</summary>
    public static VerifiedDocumentScenario WithYaml(params string[] recipients)
    {
        var scenario = Exact();
        scenario.Write(YamlDocument, SopsSamples.Yaml(recipients));
        return scenario;
    }

    /// <summary>A repository in which someone added the third recipient to both the rule and the document.</summary>
    public static VerifiedDocumentScenario WithAddedRecipient()
    {
        string[] recipients = [TestRecipients.First, TestRecipients.Second, TestRecipients.Third];
        return new(recipients, SopsSamples.Json(recipients));
    }

    /// <summary>A rule for exactly <paramref name="recipient"/> and a document with <paramref name="content"/>.</summary>
    public static VerifiedDocumentScenario For(AgeRecipient recipient, string content) => new([recipient.Value], content);

    /// <summary>Gets the full path of a repository file, given with <c>/</c> separators.</summary>
    public string PathOf(string relativePath) => Path.Join(Root, relativePath);

    /// <summary>Writes a repository file, creating its directories.</summary>
    public void Write(string relativePath, string content)
    {
        var path = PathOf(relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }

    /// <summary>Reads and checks a document of the repository.</summary>
    public async Task<Results.Result<VerifiedSopsDocument>> Read(string relativePath = Document, int maxBytes = VerifiedSopsDocument.MaxBytes) =>
        await VerifiedSopsDocument.Read(Root, TestRecipients.File(relativePath), maxBytes, TestContext.Current.CancellationToken);

    /// <summary>Reads the document and checks it against the rules of the <paramref name="trusted"/> repository.</summary>
    public async Task<Results.Result<VerifiedSopsDocument>> ReadWithRulesOf(VerifiedDocumentScenario trusted)
    {
        var token = TestContext.Current.CancellationToken;
        var rules = await SecretsConfigurationFile.Read(trusted.Root, token);
        return await VerifiedSopsDocument.Read(Root, TestRecipients.File(Document), rules, VerifiedSopsDocument.MaxBytes, token);
    }

    /// <summary>Exchanges the document for a link to it, removes it, empties it, or leaves it.</summary>
    public void Break(string kind)
    {
        var path = PathOf(Document);
        switch (kind)
        {
            case "link":
                File.Move(path, path + ".moved");
                File.CreateSymbolicLink(path, path + ".moved");
                break;
            case "missing":
                File.Delete(path);
                break;
            case "empty":
                File.WriteAllText(path, string.Empty);
                break;
        }
    }

    /// <summary>Reads a document that no other account may be able to change.</summary>
    public async Task<Results.Result<VerifiedSopsDocument>> ReadTrusted(string relativePath = Document, int maxBytes = VerifiedSopsDocument.MaxBytes)
    {
        var token = TestContext.Current.CancellationToken;
        var rules = await SecretsConfigurationFile.Read(Root, token);
        return await VerifiedSopsDocument.ReadTrusted(Root, TestRecipients.File(relativePath), rules, maxBytes, token);
    }

    /// <inheritdoc />
    public void Dispose() => directory.Dispose();

    private static string Configuration(string[] recipients) =>
        $"{{\"version\":1,\"creationRules\":[{{\"pathRegex\":\"^secrets/\",\"recipients\":[{string.Join(",", recipients.Select(static item => $"\"{item}\""))}],\"minimumRecipients\":{recipients.Length}}}]}}";
}
