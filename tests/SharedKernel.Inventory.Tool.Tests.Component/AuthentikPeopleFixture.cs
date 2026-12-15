using System.CommandLine;
using SharedKernel.Testing.Http;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Runs the people commands against an in-memory instance and rejects any transcript that discloses the token, a link or a recovery code.</summary>
internal sealed class AuthentikPeopleFixture : IDisposable
{
    /// <summary>Synthetic declaration of two people, one of them an administrator.</summary>
    internal const string Declaration = """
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
    internal FakePeopleAuthentik Server { get; } = new();

    /// <summary>Gets how many times the tool asked for the credential.</summary>
    internal int SecretReads { get; private set; }

    /// <summary>Gets a path inside the private temporary directory.</summary>
    internal string PathOf(string name) => Path.Join(directory.Path, name);

    /// <summary>Adds the two declared people exactly as declared, with a password each.</summary>
    internal void SeedConverged()
    {
        Server.AddUser("alice", "Alice Example", "alice@example.test", ["family", "admins"]);
        Server.AddUser("bob", "Bob Example", "bob@example.test", ["family"]);
    }

    /// <summary>Runs one people command and returns its exit code and complete transcript, which is checked for secrets.</summary>
    internal async Task<(int ExitCode, string Output)> Run(string verb, string declaration = Declaration, string[]? extra = null, string? token = FakePeopleAuthentik.Token, string? delegateToken = FakePeopleAuthentik.DelegateToken)
    {
        var (exitCode, output, error) = await RunStreams(verb, declaration, extra, token, delegateToken);
        return (exitCode, output + error);
    }

    /// <summary>Runs one people verb and returns its exit code, standard output and standard error apart; the transcript is checked for secrets.</summary>
    internal async Task<(int ExitCode, string Output, string Error)> RunStreams(string verb, string declaration = Declaration, string[]? extra = null, string? token = FakePeopleAuthentik.Token, string? delegateToken = FakePeopleAuthentik.DelegateToken)
    {
        var path = PathOf("private-authentik.yml");
        await File.WriteAllTextAsync(path, declaration, TestContext.Current.CancellationToken);
        var root = new RootCommand { AuthentikCommandLine.Create(openPeopleTransport: () => new DelegateHttpMessageHandler(Server.Handle), readPeopleSecret: Secret) };
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var result = await root.Parse(["authentik", "people", verb, "--site", path, .. extra ?? []]).InvokeAsync(
            new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);
        var transcript = output.ToString() + error;
        transcript.ShouldNotContain(FakePeopleAuthentik.Token, StringComparison.Ordinal);
        transcript.ShouldNotContain("wrong-token", StringComparison.Ordinal);
        transcript.ShouldNotContain("private-authentik", StringComparison.Ordinal);
        transcript.ShouldNotContain("SECRET-RECOVERY-TOKEN", StringComparison.Ordinal);
        transcript.ShouldNotContain(FakePeopleAuthentik.Code, StringComparison.Ordinal);
        return (result, output.ToString(), error.ToString());

        string? Secret(string reference)
        {
            SecretReads++;
            return reference switch { "AK_TOKEN_REF" => token, "AK_DELEGATE_REF" => delegateToken, _ => null };
        }
    }

    /// <summary>Removes the temporary declaration and files.</summary>
    public void Dispose() => directory.Dispose();
}
