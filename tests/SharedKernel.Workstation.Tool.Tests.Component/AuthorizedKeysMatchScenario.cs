using System.Text;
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
    /// <param name="sections">The sections of the configuration.</param>
    public AuthorizedKeysMatchScenario(params string[] sections)
    {
        Harness = new WorkstationHarness(string.Join(',', sections));
        Documents = new EncryptedDocuments(Harness);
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

    /// <summary>Compares the keys for a device.</summary>
    public async Task<CommandRun> Match(string device = Desk, string member = Member) =>
        await Harness.Run(["authorized-keys", "match", "--device", device, "--member", member, .. Documents.Identity]);

    /// <inheritdoc />
    public void Dispose() => Harness.Dispose();

    private static string Entry(byte number) => $"ssh-ed25519 {SshKeys.Ed25519(number)} {Private}";
}
