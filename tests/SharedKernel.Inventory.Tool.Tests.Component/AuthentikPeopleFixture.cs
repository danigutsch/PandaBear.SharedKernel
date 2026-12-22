using System.CommandLine;
using SharedKernel.Testing.Http;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Runs the people commands against an in-memory instance and returns results that name what no transcript may disclose: the token, a link or a recovery code.</summary>
internal sealed class AuthentikPeopleFixture : IDisposable
{
    /// <summary>Synthetic declaration of two people, one of them an administrator.</summary>
    public const string Declaration = """
        version: 1
        server: https://auth.test
        operator:
          account: operator-example
          tokenRef: AK_TOKEN_REF
        delegate:
          account: helper
          tokenRef: AK_DELEGATE_REF
        people:
          adminGroup: admins
          handoff:
            - Create your master password in the vault.
          offboarding:
            - Delete their file-share account
          members:
            - username: alice
              displayName: Alice Example
              email: alice@example.test
              groups: [family, admins]
            - username: bob
              displayName: Bob Example
              email: bob@example.test
              groups: [family]
        """;
    private readonly TemporaryDirectory directory = new();

    /// <summary>Gets the instance that answers the tool.</summary>
    public FakePeopleAuthentik Server { get; } = new();

    /// <summary>Gets how many times the tool asked for the credential.</summary>
    public int SecretReads { get; private set; }

    /// <summary>Gets a path inside the private temporary directory.</summary>
    public string PathOf(string name) => Path.Join(directory.Path, name);

    /// <summary>Creates a fixture whose instance already holds the two declared people.</summary>
    public static AuthentikPeopleFixture Converged()
    {
        var fixture = new AuthentikPeopleFixture();
        fixture.SeedConverged();
        return fixture;
    }

    /// <summary>Adds the two declared people exactly as declared, with a password each.</summary>
    public void SeedConverged()
    {
        Server.AddUser("alice", "Alice Example", "alice@example.test", ["family", "admins"]);
        Server.AddUser("bob", "Bob Example", "bob@example.test", ["family"]);
    }

    /// <summary>Runs one people command and returns its exit code and complete transcript, which carries the secrecy check.</summary>
    public async Task<ScreenedRun> Run(string verb, string declaration = Declaration, string[]? extra = null, string? token = FakePeopleAuthentik.Token, string? delegateToken = FakePeopleAuthentik.DelegateToken)
    {
        var run = await RunStreams(verb, declaration, extra, token, delegateToken);
        return run.Merged();
    }

    /// <summary>Runs one people verb and returns its exit code, standard output and standard error apart; the result carries the secrecy check.</summary>
    public async Task<ScreenedRun> RunStreams(string verb, string declaration = Declaration, string[]? extra = null, string? token = FakePeopleAuthentik.Token, string? delegateToken = FakePeopleAuthentik.DelegateToken)
    {
        var path = PathOf("private-authentik.yml");
        await File.WriteAllTextAsync(path, declaration, TestContext.Current.CancellationToken);
        var root = new RootCommand { AuthentikCommandLine.Create(openPeopleTransport: () => new DelegateHttpMessageHandler(Server.Handle), readPeopleSecret: Secret) };
        var run = await InventoryCommandHarness.Capture(root.Parse(["authentik", "people", verb, "--site", path, .. extra ?? []]));
        var screening = new Screening([run.Output + run.Error], [FakePeopleAuthentik.Token, "wrong-token", "private-authentik", "SECRET-RECOVERY-TOKEN", FakePeopleAuthentik.Code]);
        return new ScreenedRun(run.ExitCode, run.Output, run.Error, screening);

        string? Secret(string reference)
        {
            SecretReads++;
            return reference switch { "AK_TOKEN_REF" => token, "AK_DELEGATE_REF" => delegateToken, _ => null };
        }
    }

    /// <summary>Removes the temporary declaration and files.</summary>
    public void Dispose() => directory.Dispose();
}
