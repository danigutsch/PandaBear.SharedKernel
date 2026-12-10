using System.Text;
using SharedKernel.Processes;
using SharedKernel.Secrets;
using SharedKernel.Secrets.Sops;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>A synthetic site with real age, sops and git: a key that the test generates, encrypted files, and a repository, all in a temporary directory.</summary>
internal sealed class RealSite : IDisposable
{
    private readonly TemporaryDirectory directory = new();
    private readonly string age = PathExecutableResolver.Default.Find("age-keygen") ?? string.Empty;
    private readonly string git = PathExecutableResolver.Default.Find("git") ?? string.Empty;
    private readonly SystemToolRunner runner = new();
    private string recipient = string.Empty;

    /// <summary>Gets the store's directory, which is also the repository.</summary>
    internal string Root => directory.Path;

    /// <summary>Gets the identity file that the test generated.</summary>
    internal string Identity => Path.Join(directory.Path, "identity.txt");

    /// <summary>Generates the key and starts the repository.</summary>
    internal async Task Start()
    {
        var token = TestContext.Current.CancellationToken;
        using var keygen = await runner.Run(new ToolRequest(age, ["-o", Identity]), token);
        recipient = keygen.StandardError.Split(' ').Last().Trim();
        await Git("init", "--quiet");
    }

    /// <summary>Encrypts a YAML document to the generated key and writes it under the store.</summary>
    internal async Task Encrypt(string relative, string yaml, string? toRecipient = null)
    {
        var token = TestContext.Current.CancellationToken;
        var tool = new ProcessSopsTool(runner, PathExecutableResolver.Default.Find("sops")!);
        var recipients = AgeRecipientSet.Create([AgeRecipient.Create(toRecipient ?? recipient).Value]).Value;
        var encrypted = await tool.Encrypt(SopsFormat.Yaml, recipients, Encoding.UTF8.GetBytes(yaml), token);
        var path = Path.Join(directory.Path, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, encrypted.Value, token);
    }

    /// <summary>Writes a site declaration whose only recipient group holds the generated key (or <paramref name="other"/> when given), and declares the files.</summary>
    internal void Declare(string relative, string[] files, string? other = null)
    {
        var secrets = string.Concat(files.Select(static file => $"  - path: {file}\n    recipientGroup: operators\n"));
        File.WriteAllText(Path.Join(directory.Path, relative), $"schemaVersion: 1\nnetworks:\n  - id: management\nroles:\n  - id: forge\n    requiredHardwareFacts: [architecture]\nhosts:\n  - id: node\n    roles: [forge]\n    addresses:\n      - network: management\n        value: 192.0.2.41\n    hardwareFacts:\n      architecture: x86_64\nrecipientGroups:\n  - id: operators\n    shared: false\n    admins:\n      - {other ?? recipient}\n    owners: []\nsecrets:\n{secrets}");
    }

    /// <summary>Generates another key and returns its recipient, as a second operator would have.</summary>
    internal async Task<string> OtherRecipient()
    {
        using var keygen = await runner.Run(new ToolRequest(age, ["-o", Path.Join(directory.Path, "other-identity.txt")]), TestContext.Current.CancellationToken);
        return keygen.StandardError.Split(' ').Last().Trim();
    }

    /// <summary>Gets the recipient that the generated key has.</summary>
    internal string Recipient => recipient;

    /// <summary>Commits every file.</summary>
    internal async Task Commit()
    {
        await Git("add", "--all");
        await Git("-c", "user.name=fixture", "-c", "user.email=fixture@example.test", "-c", "commit.gpgsign=false", "commit", "--quiet", "--message", "fixture");
    }

    /// <summary>Reads a file as the store holds it.</summary>
    internal string Read(string relative) => File.ReadAllText(Path.Join(directory.Path, relative));

    /// <summary>Opens a custody over the real programs.</summary>
    internal SiteCustody Custody(string credentials)
    {
        File.WriteAllText(Path.Join(directory.Path, "credentials.yml"), credentials);
        var map = CredentialMap.Read(Path.Join(directory.Path, "credentials.yml"), TestContext.Current.CancellationToken).GetAwaiter().GetResult();
        return new SiteCustody(map, new SiteStore(directory.Path, AgeIdentityRef.Create(Identity).Value, SiteStoreTools.System), TestContext.Current.CancellationToken);
    }

    /// <summary>Opens the store over the real programs.</summary>
    internal SiteStore Store() => new(directory.Path, AgeIdentityRef.Create(Identity).Value, SiteStoreTools.System);

    /// <summary>Removes the key, the files and the repository.</summary>
    public void Dispose() => directory.Dispose();

    private async Task Git(params string[] arguments)
    {
        using var result = await runner.Run(new ToolRequest(git, ["-C", directory.Path, .. arguments], null, default, directory.Path), TestContext.Current.CancellationToken);
        result.ExitCode.ShouldBe(0, result.StandardError);
    }
}
