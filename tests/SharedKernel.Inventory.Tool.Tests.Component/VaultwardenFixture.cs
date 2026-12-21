using System.CommandLine;
using System.Text;
using System.Text.Json.Nodes;
using SharedKernel.Cryptography;
using SharedKernel.Results;
using SharedKernel.Secrets;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Runs the <c>vaultwarden sync</c> commands against an in-memory server and rejects any transcript that discloses a password, a value, a token or a key, and any read verb that changes the server.</summary>
internal sealed class VaultwardenFixture : IDisposable
{
    /// <summary>The sync account's master password.</summary>
    public const string MasterPassword = "master-secret-value";

    /// <summary>The first item's value.</summary>
    public const string AlphaValue = "alpha-secret-value";

    /// <summary>The second item's value.</summary>
    public const string BetaValue = "beta-secret-value";

    /// <summary>The account address.</summary>
    public const string Email = "sync@example.test";

    /// <summary>A complete synthetic declaration whose key derivation is the smallest that the tool accepts.</summary>
    public const string Declaration = """
        version: 1
        endpoint: https://vault.example.test
        account:
          email: sync@example.test
          name: Sync
          passwordRef: MASTER_REF
          register: true
          kdf: {type: argon2id, iterations: 2, memoryMiB: 16, parallelism: 1}
        organization:
          name: Home
          create: true
        collection: Shared
        items:
          - {name: alpha token, kind: note, secret: "app.sops.yaml#vault.alpha", field: token}
          - {name: beta login, secret: "app.sops.yaml#vault.beta", username: svc, uri: "https://beta.example.test"}
        """;

    private readonly TemporaryDirectory directory = new();

    /// <summary>Initializes the secrets and an empty server.</summary>
    public VaultwardenFixture()
    {
        Variables["MASTER_REF"] = MasterPassword;
        Stored["app.sops.yaml#vault.alpha"] = AlphaValue;
        Stored["app.sops.yaml#vault.beta"] = BetaValue;
    }

    /// <summary>Creates a fixture whose server already holds everything the declaration asks for, because <c>apply</c> ran once and succeeded.</summary>
    /// <exception cref="InvalidOperationException">The first <c>apply</c> did not exit with code 0, so the starting state was not reached.</exception>
    public static async Task<VaultwardenFixture> Converged()
    {
        var fixture = new VaultwardenFixture();
        var (exitCode, output) = await fixture.Run("apply");
        if (exitCode != 0)
        {
            fixture.Dispose();
            throw new InvalidOperationException($"The first apply exited with code {exitCode}: {output}");
        }

        return fixture;
    }

    /// <summary>Gets the server.</summary>
    public FakeVaultwardenVault Server { get; } = new();

    /// <summary>Gets the environment that supplies the master password.</summary>
    public Dictionary<string, string> Variables { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the encrypted store's values, by reference.</summary>
    public Dictionary<string, string> Stored { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the encrypted store's raw values, by reference; these win over <see cref="Stored"/>.</summary>
    public Dictionary<string, byte[]> StoredBytes { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets or sets a value indicating whether the tool reads the master password through the site custody instead of <see cref="Variables"/>.</summary>
    public bool ThroughCustody { get; set; }

    /// <summary>Gets how many times the tool opened a transport.</summary>
    public int Transports { get; private set; }

    /// <summary>Gets how many times the tool read the encrypted store.</summary>
    public int StoreReads { get; private set; }

    /// <summary>Gets how many times a transport was disposed.</summary>
    public int TransportDisposals { get; private set; }

    /// <summary>Gets or sets the time the whole run may take, or <see langword="null"/> for the tool's own limit.</summary>
    public TimeSpan? Deadline { get; set; }

    /// <summary>Gets or sets a value indicating whether the server never answers.</summary>
    public bool Hang { get; set; }

    /// <summary>Gets or sets the self-test, or <see langword="null"/> for the real one.</summary>
    public Func<bool>? SelfTest { get; set; }

    /// <summary>Gets or sets a status that every response gets instead of the fake's answer, or <see langword="null"/>.</summary>
    public System.Net.HttpStatusCode? Failure { get; set; }

    /// <summary>Gets or sets an exception that every request throws instead of being answered, or <see langword="null"/>.</summary>
    public Exception? Fault { get; set; }

    /// <summary>Gets or sets a function that may replace the body of any successful JSON answer, given the request path and the body, or <see langword="null"/> to leave answers alone.</summary>
    public Func<string, JsonNode?, JsonNode?>? Rewrite { get; set; }

    /// <summary>Gets the directory that holds the declaration and any staged file.</summary>
    public string Directory => directory.Path;

    /// <summary>Runs one verb and returns its exit code and complete transcript.</summary>
    /// <param name="verb">The verb.</param>
    /// <param name="declaration">The declaration text.</param>
    /// <param name="inventory">The path of a site inventory whose recipient policy is checked, or <see langword="null"/>.</param>
    public async Task<(int ExitCode, string Output)> Run(string verb, string declaration = Declaration, string? inventory = null)
    {
        var writesBefore = Server.Writes.Count;
        var path = Path.Join(directory.Path, "private-vault.yml");
        await File.WriteAllTextAsync(path, declaration, TestContext.Current.CancellationToken);
        var worker = new VaultwardenOperator(Open, ThroughCustody ? null : Variables.GetValueOrDefault, Read, SelfTest, Deadline);
        var root = new RootCommand { VaultwardenCommandLine.Create(sync: worker) };
        string[] arguments = inventory is null ? ["vaultwarden", "sync", verb, "--site", path] : ["vaultwarden", "sync", verb, "--site", path, "--inventory", inventory];
        var run = await InventoryCommandHarness.Capture(root.Parse(arguments));
        var transcript = run.Output + run.Error;
        foreach (var secret in new[] { MasterPassword, AlphaValue, BetaValue, "fixture-token", "fixture-verification-token", "private-vault", "literal-value", "hunter2" }.Concat(Stored.Values.Where(static value => value.Length > 0)))
        {
            transcript.ShouldNotContain(secret, StringComparison.Ordinal);
        }

        if (verb != "apply")
        {
            Server.Writes.Count.ShouldBe(writesBefore);
        }

        return (run.ExitCode, transcript);
    }

    /// <summary>Runs one verb and requires its exact exit code and transcript.</summary>
    public async Task Expect(string verb, int exitCode, string output) => await Expect(verb, Declaration, exitCode, output);

    /// <summary>Runs one verb against a declaration and requires its exact exit code and transcript.</summary>
    public async Task Expect(string verb, string declaration, int exitCode, string output)
    {
        var result = await Run(verb, declaration);
        result.ExitCode.ShouldBe(exitCode, result.Output);
        result.Output.ShouldBe(output);
    }

    /// <summary>Opens the sync account's user key the way a signed-in client does.</summary>
    public BitwardenKey UserKey()
    {
        var kdf = new BitwardenKdf(true, 2, 16, 1);
        var master = BitwardenKeys.MasterKey(Encoding.UTF8.GetBytes(MasterPassword), Email, kdf);
        using var stretched = BitwardenKeys.Stretch(master);
        return new BitwardenKey(BitwardenEncString.Decrypt(Server.Account!["userSymmetricKey"]!.GetValue<string>(), stretched));
    }

    /// <summary>Opens the organization key the way a signed-in member does, so that a test can read what the server holds.</summary>
    public BitwardenKey OrganizationKey()
    {
        var kdf = new BitwardenKdf(true, 2, 16, 1);
        var password = Encoding.UTF8.GetBytes(MasterPassword);
        var master = BitwardenKeys.MasterKey(password, Email, kdf);
        using var stretched = BitwardenKeys.Stretch(master);
        using var user = new BitwardenKey(BitwardenEncString.Decrypt(Server.Account!["userSymmetricKey"]!.GetValue<string>(), stretched));
        var privateKey = BitwardenEncString.Decrypt(Server.Account["userAsymmetricKeys"]!["encryptedPrivateKey"]!.GetValue<string>(), user);
        return new BitwardenKey(BitwardenRsa.Unwrap(Server.WrappedOrganizationKey!, privateKey));
    }

    /// <summary>Stores an item that a person created in the collection, encrypted under the organization key.</summary>
    /// <param name="name">The item name.</param>
    /// <param name="type">1 for a login, 2 for a secure note.</param>
    /// <param name="password">The login password, or <see langword="null"/>.</param>
    /// <param name="extras">Further addresses, custom fields and a second-factor seed that the site does not own.</param>
    public JsonObject Seed(string name, int type, string? password = null, bool extras = false)
    {
        using var key = OrganizationKey();
        var document = new JsonObject
        {
            ["id"] = Guid.NewGuid().ToString(),
            ["type"] = type,
            ["organizationId"] = Server.OrganizationId,
            ["encryptedFor"] = Server.Account!["id"]!.GetValue<string>(),
            ["collectionIds"] = new JsonArray(Server.CollectionId),
            ["deletedDate"] = null,
            ["folderId"] = null,
            ["favorite"] = false,
            ["reprompt"] = 0,
            ["name"] = BitwardenEncString.EncryptText(name, key),
            ["notes"] = null
        };
        if (type == 1)
        {
            document["login"] = new JsonObject
            {
                ["username"] = BitwardenEncString.EncryptText("someone", key),
                ["password"] = BitwardenEncString.EncryptText(password ?? "seeded", key),
                ["totp"] = extras ? BitwardenEncString.EncryptText("totp-seed-value", key) : null,
                ["uris"] = new JsonArray(new JsonObject { ["uri"] = BitwardenEncString.EncryptText("https://person.example.test", key), ["match"] = null })
            };
        }
        else
        {
            document["secureNote"] = new JsonObject { ["type"] = 0 };
        }

        document["fields"] = extras
            ? new JsonArray(new JsonObject { ["name"] = BitwardenEncString.EncryptText("recovery", key), ["value"] = BitwardenEncString.EncryptText("recovery-code-value", key), ["type"] = 0 })
            : new JsonArray();
        Server.Put(document);
        return document;
    }

    /// <summary>Decrypts a text field of a stored item.</summary>
    public static string Text(JsonNode? encrypted, BitwardenKey key) => BitwardenEncString.DecryptText(encrypted!.GetValue<string>(), key);

    /// <summary>Removes the temporary declaration.</summary>
    public void Dispose() => directory.Dispose();

    private CountingHandler Open()
    {
        Transports++;
        return new CountingHandler(Answer, () => TransportDisposals++);
    }

    private async Task<HttpResponseMessage> Answer(HttpRequestMessage request, CancellationToken ct)
    {
        if (Hang)
        {
            await Task.Delay(Timeout.Infinite, ct);
        }

        if (Fault is not null)
        {
            throw Fault;
        }

        if (Failure is { } status)
        {
            return new HttpResponseMessage(status);
        }

        var response = await Server.Handle(request, ct).ConfigureAwait(false);
        if (Rewrite is null || !response.IsSuccessStatusCode || response.Content.Headers.ContentType?.MediaType != "application/json")
        {
            return response;
        }

        using (response)
        {
            return await Replace(request, response, ct).ConfigureAwait(false);
        }
    }

    private async Task<HttpResponseMessage> Replace(HttpRequestMessage request, HttpResponseMessage response, CancellationToken ct)
    {
        var text = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        var changed = Rewrite!(request.RequestUri!.AbsolutePath.TrimStart('/'), text.Length == 0 ? null : JsonNode.Parse(text));
        return new HttpResponseMessage(response.StatusCode) { Content = new StringContent(changed?.ToJsonString() ?? string.Empty, Encoding.UTF8, "application/json") };
    }

    private Task<Result<SecretBytes>> Read(string root, SecretRef reference, string? identity, CancellationToken ct)
    {
        StoreReads++;
        if (StoredBytes.TryGetValue(reference.ToString(), out var raw))
        {
            return Task.FromResult(Result.Ok(SecretBytes.CopyOf(raw)));
        }

        return Task.FromResult(Stored.TryGetValue(reference.ToString(), out var value) ? Result.Ok(SecretBytes.CopyOf(Encoding.UTF8.GetBytes(value))) : Result.Error<SecretBytes>("missing"));
    }
}
