using System.Text;
using SharedKernel.Secrets;
using SharedKernel.Secrets.Tests.Unit;
using SharedKernel.Workstation.Tests.Unit;

namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>A device whose encrypted document declares one key, and a program that offers keys on standard input.</summary>
internal sealed class AuthorizedKeysMatchScenario : IDisposable
{
    /// <summary>The device of the declared document.</summary>
    public const string Desk = "example-desk";

    /// <summary>The name of the member that has the offered keys.</summary>
    public const string Member = "sshKeys";

    /// <summary>A text of the offered document that no message may have.</summary>
    public const string Private = "private-comment";

    /// <summary>Creates the device.</summary>
    /// <param name="sections">The sections of the configuration, as JSON properties.</param>
    /// <param name="secretsRoot">The root of the encrypted files, relative to the root of the host.</param>
    public AuthorizedKeysMatchScenario(string sections = "", string secretsRoot = "")
    {
        Harness = new WorkstationHarness(sections);
        Documents = new EncryptedDocuments(Harness, secretsRoot);
        Offer(Declared);
    }

    /// <summary>Gets an entry with the declared key and another comment.</summary>
    public static string Declared => Entry(2);

    /// <summary>Gets an entry with a key that is not declared.</summary>
    public static string Other => Entry(3);

    /// <summary>Gets the host.</summary>
    public WorkstationHarness Harness { get; }

    /// <summary>Gets the encrypted files and the program that decrypts them.</summary>
    public EncryptedDocuments Documents { get; }

    /// <summary>Creates a device with the declaration of the documents and nothing else.</summary>
    public static AuthorizedKeysMatchScenario WithDocuments() => new(EncryptedDocuments.Declaration);

    /// <summary>Creates a device whose encrypted files and their rules are only below another root.</summary>
    public static AuthorizedKeysMatchScenario WithDocumentsBelow(string secretsRoot) => new(EncryptedDocuments.Declaration, secretsRoot);

    /// <summary>Creates a device whose document is an item of a vault.</summary>
    public static AuthorizedKeysMatchScenario WithVault(bool isLocked)
    {
        AuthorizedKeysMatchScenario scenario = new(""" "documents": { "authorizedKeys": { "vaultItem": "keys" } } """);
        scenario.Harness.Vault = new FakeVault { IsLocked = isLocked, Items = { ("keys", scenario.Documents.KeysText) } };
        scenario.Harness.Write(VaultConfiguration.RelativePath, """{ "version": 1, "program": "/usr/bin/rbw" }""");
        return scenario;
    }

    /// <summary>Puts a list with the entries on standard input.</summary>
    public void Offer(params string[] entries) =>
        Harness.Input = $$"""{ "other": "{{Private}}", "{{Member}}": [{{string.Join(", ", entries.Select(static entry => $"\"{entry}\""))}}] }""";

    /// <summary>Puts the present document on a standard input that keeps the buffers it fills.</summary>
    public BufferKeepingStream KeepBuffers()
    {
        BufferKeepingStream stream = new(Encoding.UTF8.GetBytes(Harness.Input!));
        Harness.InputStream = stream;
        return stream;
    }

    /// <summary>Compares the keys for the device without naming an identity file.</summary>
    public async Task<CommandRun> MatchWithoutIdentity() => await Harness.Run("authorized-keys", "match", "--device", Desk, "--member", Member);

    /// <summary>Compares the keys for a device.</summary>
    public async Task<CommandRun> Match(string device = Desk, string member = Member) =>
        await Harness.Run(["authorized-keys", "match", "--device", device, "--member", member, .. Documents.Identity]);

    /// <summary>Compares the keys for the device in a run that can be canceled.</summary>
    public async Task<CommandRun> Match(CancellationToken cancellationToken) =>
        await Harness.Run(cancellationToken, ["authorized-keys", "match", "--device", Desk, "--member", Member, .. Documents.Identity]);

    /// <summary>Compares the keys for the device with the encrypted files below another root.</summary>
    public async Task<CommandRun> MatchBelow(string secretsRoot) => await Harness.Run(
        ["authorized-keys", "match", "--device", Desk, "--member", Member, "--secrets-root", secretsRoot, .. Documents.Identity]);

    /// <inheritdoc />
    public void Dispose() => Harness.Dispose();

    private static string Entry(byte number) => $"ssh-ed25519 {SshKeys.Ed25519(number)} {Private}";
}
