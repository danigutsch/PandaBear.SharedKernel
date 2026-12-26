using System.Net;

namespace SharedKernel.Repositories.GitHub.Tests.Unit;

/// <summary>A public key file and a GitHub that answers from a script.</summary>
internal sealed class SigningKeyCheck : IDisposable
{
    private readonly TemporaryDirectory _directory = new();
    private readonly HttpClient _client;

    /// <summary>Writes the public key file.</summary>
    public SigningKeyCheck(string content = "ssh-ed25519 AAAAAgentKey agent@example.invalid\n")
    {
        _client = new HttpClient(Handler, disposeHandler: false);
        File.WriteAllText(KeyPath, content);
    }

    /// <summary>Gets the handler that answers and records the requests.</summary>
    public TestHttpMessageHandler Handler { get; } = new();

    private string KeyPath => Path.Join(_directory.Path, "agent.pub");

    /// <summary>Adds an answer to the next request.</summary>
    public void Answer(string json) => Handler.EnqueueJson(HttpStatusCode.OK, json);

    /// <summary>Checks the key.</summary>
    public async Task<CommandRun> Run(string account = "octo-agent")
    {
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var exitCode = await GitHubSigningKeyVerifier.Run(_client, account, KeyPath, output, error, TestContext.Current.CancellationToken);
        return new CommandRun(exitCode, output.ToString(), error.ToString());
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _client.Dispose();
        Handler.Dispose();
        _directory.Dispose();
    }
}
