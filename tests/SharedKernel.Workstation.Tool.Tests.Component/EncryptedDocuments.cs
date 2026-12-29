using SharedKernel.Results;
using SharedKernel.Secrets;
using SharedKernel.Secrets.Tests.Unit;
using SharedKernel.Workstation.Tests.Unit;

namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>Two encrypted files with their creation rule below the root of a host, and the program that decrypts them.</summary>
internal sealed class EncryptedDocuments
{
    /// <summary>The three sections that need a document.</summary>
    public const string Sections = """
        "privateFiles": { "receipt": "receipt", "files": [{ "target": "new/token", "format": "raw", "member": "token" }] },
        "sshClient": { "fragment": "example.conf", "knownHosts": "example_hosts" },
        "authorizedKeys": { "marker": "# Example v1", "recovery": ".example-recovery" }
        """;

    /// <summary>The file of each section.</summary>
    public const string Declaration = """
        "documents": {
          "privateFiles": { "file": "hosts/example.sops.json", "member": "applications" },
          "sshClient": { "file": "hosts/example.sops.json", "member": "sshHosts" },
          "authorizedKeys": { "file": "hosts/example-keys.sops.json" }
        }
        """;

    /// <summary>A value of the decrypted file.</summary>
    public const string Secret = "disposable-value-7f3a";

    /// <summary>The file with the hosts and the private values.</summary>
    public const string Hosts = "hosts/example.sops.json";

    /// <summary>The file with the authorized keys.</summary>
    public const string Keys = "hosts/example-keys.sops.json";

    /// <summary>The content of the identity file.</summary>
    public const string IdentityText = "a synthetic identity";

    private const string KeysMember = "keys";

    private readonly WorkstationHarness _harness;
    private readonly string _directory;

    /// <summary>Writes the files and their rule.</summary>
    /// <param name="harness">The host.</param>
    /// <param name="directory">The root of the encrypted files, relative to the root of the host.</param>
    public EncryptedDocuments(WorkstationHarness harness, string directory = "")
    {
        _harness = harness;
        _directory = directory;
        Sops = new FakeSopsTool(Decrypt);
        harness.FindSops = () => Sops;
        harness.Write("identity.txt", IdentityText);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(IdentityFile, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
        Write(
            SecretsConfigurationFile.RelativePath,
            $$"""{ "version": 1, "creationRules": [{ "pathRegex": "^hosts/", "recipients": ["{{TestRecipients.First}}", "{{TestRecipients.Second}}"], "minimumRecipients": 2 }] }""");
        Write(Hosts, SopsSamples.Json([TestRecipients.First, TestRecipients.Second]));
        Write(Keys, KeysFile([TestRecipients.First, TestRecipients.Second]));
    }

    /// <summary>Configures private files from the vault item <c>files (desk)</c> and SSH hosts from an encrypted file.</summary>
    public static EncryptedDocuments BesideVault(WorkstationHarness harness)
    {
        ArgumentNullException.ThrowIfNull(harness);
        harness.Configure("""
            "privateFiles": { "receipt": "receipt", "files": [{ "target": "new/token", "format": "raw", "member": "token" }] },
            "sshClient": { "fragment": "example.conf", "knownHosts": "example_hosts" },
            "documents": { "privateFiles": { "vaultItem": "files (desk)" }, "sshClient": { "file": "hosts/example.sops.json", "member": "sshHosts" } }
            """);
        return new EncryptedDocuments(harness);
    }

    /// <summary>Gets the program that decrypts.</summary>
    public FakeSopsTool Sops { get; }

    /// <summary>Gets the decrypted texts that the program returned.</summary>
    public List<SecretBytes> Decrypted { get; } = [];

    /// <summary>Gets or sets the decrypted text of <see cref="Hosts"/>.</summary>
    public string HostsText { get; set; } = $$"""
        { "applications": { "token": "{{Secret}}" }, "sshHosts": { "version": 1, "hosts": [{ "alias": "example", "ed25519HostKeys": ["{{SshKeys.Ed25519(1)}}"] }] } }
        """;

    /// <summary>Gets or sets the decrypted text of <see cref="Keys"/>.</summary>
    public string KeysText { get; set; } = $$"""{ "version": 1, "device": "example-desk", "authorizedKeys": ["ssh-ed25519 {{SshKeys.Ed25519(2)}} example"] }""";

    /// <summary>Gets or sets why the program decrypts nothing.</summary>
    public string? Refusal { get; set; }

    /// <summary>Gets or sets what happens while the program decrypts.</summary>
    public Action Decrypting { get; set; } = static () => { };

    /// <summary>Gets the option that names the identity file.</summary>
    public string[] Identity => ["--identity", IdentityFile];

    /// <summary>Gets the identity file, which only its owner can use.</summary>
    public string IdentityFile => Path.Join(_harness.Root, "identity.txt");

    /// <summary>Writes a file below the root of the encrypted files.</summary>
    public void Write(string path, string content) => _harness.Write(Path.Join(_directory, path), content);

    /// <summary>Encrypts a file to one recipient, which its rule does not allow.</summary>
    public void WriteForOtherRecipients(string path) => Write(path, SopsSamples.Json([TestRecipients.First]));

    /// <summary>Encrypts <see cref="Keys"/> to the first recipient, and writes a rule that allows exactly the first recipient.</summary>
    public void AllowOnlyFirstRecipient()
    {
        Write(Keys, KeysFile([TestRecipients.First]));
        Write(
            SecretsConfigurationFile.RelativePath,
            $$"""{ "version": 1, "creationRules": [{ "pathRegex": "^hosts/", "recipients": ["{{TestRecipients.First}}"], "minimumRecipients": 1 }] }""");
    }

    /// <summary>Moves the hosts of the decrypted text below the objects that a path with <c>.</c> between the names leads through.</summary>
    public void NestHosts(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var parents = path.Split('.')[..^1];
        var opened = string.Concat(parents.Select(static name => $"\"{name}\": {{ "));
        HostsText = HostsText.Replace("\"sshHosts\"", $"{opened}\"sshHosts\"", StringComparison.Ordinal).TrimEnd() + string.Concat(parents.Select(static _ => " }"));
    }

    /// <summary>Makes a file, the identity, or the decrypted text one that <c>converge</c> refuses.</summary>
    public void Break(string problem)
    {
        switch (problem)
        {
            case "identity":
                Refusal = "no identity matched";
                break;
            case "recipients":
                WriteForOtherRecipients(Hosts);
                break;
            case "changed":
                Decrypting = () => Write(Hosts, SopsSamples.Json([TestRecipients.First, TestRecipients.Second], dataMembers: $",\"changed\":\"{SopsSamples.Encrypted}\""));
                break;
            case "missing":
                File.Delete(Path.Join(_harness.Root, Hosts));
                break;
            case "member":
                HostsText = $$"""{ "applications": { "sshHosts": "{{Secret}}" } }""";
                break;
            case "no-value":
                HostsText = HostsText.Replace("\"token\"", "\"other\"", StringComparison.Ordinal);
                break;
            default:
                HostsText = $$"""{ "applications": { "token": "{{Secret}}" }, "sshHosts": { "version": 1, "hosts": "{{Secret}}" } }""";
                break;
        }
    }

    /// <summary>Makes the identity file one that is not a private file.</summary>
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public void BreakIdentity(string kind)
    {
        if (kind == "shared")
        {
            File.SetUnixFileMode(IdentityFile, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead);
            return;
        }

        var moved = IdentityFile + ".moved";
        File.Move(IdentityFile, moved);
        if (kind == "link")
        {
            _ = File.CreateSymbolicLink(IdentityFile, moved);
        }
        else if (kind == "directory")
        {
            _ = Directory.CreateDirectory(IdentityFile);
        }
    }

    private static string KeysFile(string[] recipients) => SopsSamples.Json(recipients, dataMembers: $",\"{KeysMember}\":\"{SopsSamples.Encrypted}\"");

    private Result<SecretBytes> Decrypt(string file)
    {
        Decrypting();
        if (Refusal is not null)
        {
            return Result.Error<SecretBytes>(Refusal);
        }

        var text = File.ReadAllText(file).Contains($"\"{KeysMember}\"", StringComparison.Ordinal)
            ? KeysText
            : HostsText;
        var decrypted = SecretBytes.CopyOf(System.Text.Encoding.UTF8.GetBytes(text));
        Decrypted.Add(decrypted);
        return Result.Ok(decrypted);
    }
}
