using System.CommandLine;
using System.Security.Cryptography;
using System.Text;
using SharedKernel.Testing.Http;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Runs <c>recovery verify</c> against an in-memory Authentik and Vaultwarden, and rejects any transcript that discloses a credential, a token, a cookie or vault content.</summary>
internal sealed class RecoveryFixture : IDisposable
{
    /// <summary>The synthetic declaration.</summary>
    internal static readonly string Declaration = $"""
        version: 1
        authentik:
          server: https://auth.test
          username: tester
          passwordRef: TEST_PASSWORD_REF
          totpSecretRef: TEST_TOTP_REF
          application:
            slug: app-one
            clientId: client-one
            clientSecretRef: TEST_CLIENT_SECRET_REF
            redirectUri: https://app.test/callback
          forwardAuth: https://app.test
        vaultwarden:
          server: https://vault.test
          email: tester@example.test
          userId: {FakeRecoveryVault.UserId}
          apiKeyRef: TEST_API_KEY_REF
          cipherId: {FakeRecoveryVault.CipherId}
          attachment:
            id: {FakeRecoveryVault.AttachmentId}
            sha256: {Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(FakeRecoveryVault.AttachmentBytes)))}
        """;

    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
    private readonly TemporaryDirectory directory = new();

    /// <summary>Initializes the fakes and the secrets that the declaration references.</summary>
    internal RecoveryFixture()
    {
        Authentik = new(Now);
        Secrets["TEST_PASSWORD_REF"] = FakeRecoveryAuthentik.Password;
        Secrets["TEST_TOTP_REF"] = FakeRecoveryAuthentik.TotpSecret;
        Secrets["TEST_CLIENT_SECRET_REF"] = FakeRecoveryAuthentik.ClientSecret;
        Secrets["TEST_API_KEY_REF"] = FakeRecoveryVault.ApiKey;
    }

    /// <summary>Gets the identity provider.</summary>
    internal FakeRecoveryAuthentik Authentik { get; }

    /// <summary>Gets the vault.</summary>
    internal FakeRecoveryVault Vault { get; } = new();

    /// <summary>Gets the environment that the check reads.</summary>
    internal Dictionary<string, string> Secrets { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets or sets a value indicating whether no server answers until the request is cancelled.</summary>
    internal bool Hang { get; set; }

    /// <summary>Gets or sets a value indicating whether the check reads its credentials through the site custody instead of <see cref="Secrets"/>.</summary>
    internal bool ThroughCustody { get; set; }

    /// <summary>Gets how many secrets were read.</summary>
    internal int SecretReads { get; private set; }

    /// <summary>Gets how many times a transport was opened.</summary>
    internal int Transports { get; private set; }

    /// <summary>Gets the addresses that the transports were asked to pin.</summary>
    internal List<System.Net.IPAddress?> Pins { get; } = [];

    /// <summary>Gets the total time that the check waited for a fresh authenticator step.</summary>
    internal TimeSpan Waited { get; private set; }

    /// <summary>Runs the command and returns its exit code and complete transcript.</summary>
    /// <param name="service">The service to read.</param>
    /// <param name="declaration">The declaration to write.</param>
    /// <param name="timeout">The per-request deadline argument.</param>
    /// <param name="missing">Points the command at a declaration that does not exist.</param>
    /// <param name="real">Uses the real transport.</param>
    internal async Task<(int ExitCode, string Output)> Run(string? service, string? declaration = null, string? timeout = "5", bool missing = false, bool real = false)
    {
        var path = Path.Join(directory.Path, "private-recovery.yml");
        if (!missing)
        {
            await File.WriteAllTextAsync(path, declaration ?? Declaration, TestContext.Current.CancellationToken);
        }

        var worker = new RecoveryOperator(real ? null : Open, ThroughCustody ? null : Read, new FixedTimeProvider(Now), (wait, _) =>
        {
            Waited += wait;
            return Task.CompletedTask;
        });
        var root = new RootCommand { RecoveryCommandLine.Create(worker) };
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        List<string> arguments = ["recovery", "verify", "--site", path];
        if (service is not null)
        {
            arguments.AddRange(["--service", service]);
        }

        if (timeout is not null)
        {
            arguments.AddRange(["--timeout", timeout]);
        }

        var result = await root.Parse([.. arguments]).InvokeAsync(
            new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);
        var transcript = output.ToString() + error;
        foreach (var secret in new[] { FakeRecoveryAuthentik.Password, FakeRecoveryAuthentik.TotpSecret, FakeRecoveryAuthentik.ClientSecret, FakeRecoveryVault.ApiKey, "access-value", "code-value", "session-value", "csrf-value",
            "signed-value", FakeRecoveryVault.Encrypted, "private-recovery", RecoveryTotp.Code(FakeRecoveryAuthentik.TotpSecret, Now) })
        {
            transcript.ShouldNotContain(secret, StringComparison.Ordinal);
        }

        return (result, transcript);

        string? Read(string name)
        {
            SecretReads++;
            return Secrets.GetValueOrDefault(name);
        }

        HttpMessageHandler Open(Uri origin, System.Net.IPAddress? address)
        {
            Transports++;
            Pins.Add(address);
            return new DelegateHttpMessageHandler(async (request, ct) =>
            {
                if (Hang)
                {
                    await Task.Delay(Timeout.Infinite, ct);
                }

                return request.RequestUri!.Host switch
                {
                    "auth.test" => await Authentik.Handle(request),
                    "vault.test" => await Vault.Handle(request),
                    _ => throw new InvalidOperationException("A request left the declared origins.")
                };
            });
        }
    }

    /// <summary>Removes the temporary declaration.</summary>
    public void Dispose() => directory.Dispose();
}
