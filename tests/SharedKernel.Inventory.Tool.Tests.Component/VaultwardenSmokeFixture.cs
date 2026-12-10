using System.CommandLine;
using SharedKernel.Testing.Http;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Runs <c>vaultwarden smoke</c> against an in-memory Vaultwarden and an in-memory identity provider, and rejects any transcript that discloses a token.</summary>
internal sealed class VaultwardenSmokeFixture : IDisposable
{
    /// <summary>The synthetic declaration.</summary>
    internal const string Declaration = """
        version: 1
        server: https://vault.test
        webauthnRpId: vault.test
        sso:
          provider: https://auth.test
          slug: vaultwarden
        """;
    private readonly TemporaryDirectory directory = new();

    /// <summary>Gets the vault.</summary>
    internal FakeVaultwarden Vault { get; } = new();

    /// <summary>Gets the identity provider.</summary>
    internal FakeAuthentikSignIn Provider { get; } = new();

    /// <summary>Gets or sets a value indicating whether no server answers until the request is cancelled.</summary>
    internal bool Hang { get; set; }

    /// <summary>Gets how many times the tool opened a transport.</summary>
    internal int Transports { get; private set; }

    /// <summary>Runs the command and returns its exit code and complete transcript.</summary>
    /// <param name="declaration">The declaration to write.</param>
    /// <param name="timeout">The per-request deadline argument.</param>
    /// <param name="real">Uses the real transport instead of the in-memory one.</param>
    /// <param name="missing">Points the command at a declaration that does not exist.</param>
    internal async Task<(int ExitCode, string Output)> Run(string declaration = Declaration, string timeout = "5", bool real = false, bool missing = false)
    {
        var path = Path.Join(directory.Path, "private-vaultwarden-smoke.yml");
        if (!missing)
        {
            await File.WriteAllTextAsync(path, declaration, TestContext.Current.CancellationToken);
        }

        var root = new RootCommand { VaultwardenCommandLine.Create(real ? new VaultwardenSmokeOperator() : new VaultwardenSmokeOperator(Open)) };
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var result = await root.Parse(["vaultwarden", "smoke", "--site", path, "--timeout", timeout]).InvokeAsync(
            new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);
        var transcript = output.ToString() + error;
        transcript.ShouldNotContain(FakeVaultwarden.IssuedToken, StringComparison.Ordinal);
        transcript.ShouldNotContain("private-vaultwarden-smoke", StringComparison.Ordinal);
        return (result, transcript);

        HttpMessageHandler Open()
        {
            Transports++;
            return new DelegateHttpMessageHandler(async (request, ct) =>
            {
                if (Hang)
                {
                    await Task.Delay(Timeout.Infinite, ct);
                }

                var body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(ct);
                return request.RequestUri!.Host == "vault.test" ? Vault.Handle(request, body) : Provider.Handle(request);
            });
        }
    }

    /// <summary>Removes the temporary declaration.</summary>
    public void Dispose() => directory.Dispose();
}
