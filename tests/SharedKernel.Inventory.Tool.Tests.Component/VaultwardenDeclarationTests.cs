namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that an unsafe or incomplete declaration is refused before any secret is read and before any request is sent.</summary>
public sealed class VaultwardenDeclarationTests
{
    [Theory]
    [InlineData("version: 1", "version: 2", "Only version 1 is supported")]
    [InlineData("passwordRef: MASTER_REF", "passwordRef: hunter2 is my password", "must name an environment variable")]
    [InlineData("passwordRef: MASTER_REF", "passwordRef: MASTER_REF\n  passwordSecret: \"app.sops.yaml#vault.master\"", "exactly one of passwordRef")]
    [InlineData("  passwordRef: MASTER_REF\n", "", "exactly one of passwordRef")]
    [InlineData("passwordRef: MASTER_REF", "password: literal-value", "Invalid vault declaration")]
    [InlineData("endpoint: https://vault.example.test", "endpoint: http://vault.example.test", "https origin")]
    [InlineData("endpoint: https://vault.example.test", "endpoint: https://user:pw@vault.example.test", "https origin")]
    [InlineData("endpoint: https://vault.example.test", "endpoint: https://vault.example.test/path", "https origin")]
    [InlineData("endpoint: https://vault.example.test", "endpoint: https://vault.example.test/?q=1", "https origin")]
    [InlineData("type: argon2id, iterations: 2", "type: scrypt, iterations: 2", "pbkdf2 or argon2id")]
    [InlineData("iterations: 2, memoryMiB: 16", "iterations: 1, memoryMiB: 16", "outside the supported ranges")]
    [InlineData("memoryMiB: 16", "memoryMiB: 4096", "Invalid vault declaration")]
    [InlineData("parallelism: 1", "parallelism: 17", "outside the supported ranges")]
    [InlineData("kind: note, secret: \"app.sops.yaml#vault.alpha\", field: token", "kind: wallet, secret: \"app.sops.yaml#vault.alpha\", field: token", "login or note")]
    [InlineData("{name: alpha token, kind: note, secret: \"app.sops.yaml#vault.alpha\", field: token}", "{name: alpha token, kind: note, secret: \"app.sops.yaml#vault.alpha\", field: token, username: u}", "no user name")]
    [InlineData("{name: beta login, secret", "{name: beta login, field: f, secret", "hidden field")]
    [InlineData("secret: \"app.sops.yaml#vault.beta\"", "secret: \"app.yaml#vault.beta\"", "secret reference")]
    [InlineData("secret: \"app.sops.yaml#vault.beta\"", "secret: literal-value", "secret reference")]
    [InlineData("secret: \"app.sops.yaml#vault.beta\"", "secret: \"app.sops.yaml#vault.alpha\"", "different encrypted value")]
    [InlineData("name: beta login", "name: alpha token", "different name")]
    [InlineData("name: beta login", "name: ' beta login'", "item name is invalid")]
    [InlineData("uri: \"https://beta.example.test\"", "uri: \"https://u:p@beta.example.test\"", "uri must be an absolute http or https address without a user name or password.")]
    [InlineData("uri: \"https://beta.example.test\"", "uri: \"https://user@beta.example.test\"", "uri must be an absolute http or https address without a user name or password.")]
    [InlineData("uri: \"https://beta.example.test\"", "uri: \"not a uri\"", "uri must be an absolute http or https address without a user name or password.")]
    [InlineData("uri: \"https://beta.example.test\"", "uri: \"ftp://beta.example.test/\"", "uri must be an absolute http or https address without a user name or password.")]
    [InlineData("uri: \"https://beta.example.test\"", "uri: \"mailto:a@example.test\"", "uri must be an absolute http or https address without a user name or password.")]
    [InlineData("uri: \"https://beta.example.test\"", "uri: \"https://\"", "uri must be an absolute http or https address without a user name or password.")]
    [InlineData("uri: \"https://beta.example.test\"", "uri: \"/relative/path\"", "uri must be an absolute http or https address without a user name or password.")]
    [InlineData("uri: \"https://beta.example.test\"", "uri: \"javascript:alert(1)\"", "uri must be an absolute http or https address without a user name or password.")]
    [InlineData("email: sync@example.test", "email: \"sync@exämple.test\"", "account.email must be a non-empty ASCII address without spaces; another character could derive a key that other clients cannot reproduce.")]
    [InlineData("email: sync@example.test", "email: \"sync @example.test\"", "account.email must be a non-empty ASCII address without spaces; another character could derive a key that other clients cannot reproduce.")]
    [InlineData("email: sync@example.test", "email: \"\"", "Invalid vault declaration")]
    public async Task An_unsafe_declaration_is_refused_before_a_secret_is_read_or_a_request_is_sent(string find, string replace, string expected)
    {
        // Arrange
        using var f = new VaultwardenFixture();

        // Act
        var result = await f.Run("apply", VaultwardenFixture.Declaration.Replace(find, replace, StringComparison.Ordinal));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain(expected, StringComparison.Ordinal);
        f.StoreReads.ShouldBe(0);
        f.Transports.ShouldBe(0);
        f.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Memory_above_the_declared_ceiling_is_refused()
    {
        // Arrange
        using var f = new VaultwardenFixture();
        var declaration = VaultwardenFixture.Declaration.Replace("register: true", "register: true\n  maxMemoryMiB: 32", StringComparison.Ordinal).Replace("memoryMiB: 16", "memoryMiB: 64", StringComparison.Ordinal);

        // Act
        var result = await f.Run("apply", declaration);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ShouldBeRefusedBeforeContact(f, "outside the supported ranges");
    }

    [Fact]
    public async Task A_declaration_without_items_is_refused()
    {
        // Arrange
        using var f = new VaultwardenFixture();
        var declaration = VaultwardenFixture.Declaration[..VaultwardenFixture.Declaration.IndexOf("items:", StringComparison.Ordinal)] + "items: []\n";

        // Act
        var result = await f.Run("plan", declaration);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("between 1 and 500", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_loopback_endpoint_without_tls_is_accepted_for_a_local_server()
    {
        // Arrange
        using var f = new VaultwardenFixture();

        // Act
        var result = await f.Run("plan", VaultwardenFixture.Declaration.Replace("https://vault.example.test", "http://127.0.0.1:8080", StringComparison.Ordinal));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(0, result.Output);
    }

    [Fact]
    public async Task A_missing_declaration_is_reported_without_a_path_or_content()
    {
        // Arrange
        using var f = new VaultwardenFixture();

        // Act
        var result = await f.Run("plan", "version: 1\nunknown: [\n");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(2);
        f.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_missing_master_password_variable_stops_before_any_request()
    {
        // Arrange
        using var f = new VaultwardenFixture();
        f.Variables.Clear();

        // Act
        var result = await f.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ShouldBeRefusedBeforeContact(f, "MASTER_REF is not set");
    }

    [Fact]
    public async Task A_missing_item_value_names_the_item_and_stops_before_any_request()
    {
        // Arrange
        using var f = new VaultwardenFixture();
        f.Stored.Remove("app.sops.yaml#vault.beta");

        // Act
        var result = await f.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ShouldBeRefusedBeforeContact(f, "item 'beta login'");
    }

    [Fact]
    public async Task An_empty_item_value_is_refused()
    {
        // Arrange
        using var f = new VaultwardenFixture();
        f.Stored["app.sops.yaml#vault.alpha"] = string.Empty;

        // Act, Assert
        var applyRun = await f.Run("apply");
        applyRun.ShouldNotLeakSecrets();
        applyRun.ShouldNotHaveWrittenUnlessApplying();
        applyRun.ExitCode.ShouldBe(2);
        f.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_master_password_can_come_from_the_encrypted_store()
    {
        // Arrange
        using var f = new VaultwardenFixture();
        f.Stored["app.sops.yaml#vault.master"] = VaultwardenFixture.MasterPassword;
        var declaration = VaultwardenFixture.Declaration.Replace("passwordRef: MASTER_REF", "passwordSecret: \"app.sops.yaml#vault.master\"", StringComparison.Ordinal);

        // Act
        var result = await f.Run("apply", declaration);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(0, result.Output);
        f.Variables.Clear();
        var verifyRun = await f.Run("verify", declaration);
        verifyRun.ShouldNotLeakSecrets();
        verifyRun.ShouldNotHaveWrittenUnlessApplying();
        verifyRun.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task An_unreadable_master_password_in_the_store_stops_before_any_request()
    {
        // Arrange
        using var f = new VaultwardenFixture();
        var declaration = VaultwardenFixture.Declaration.Replace("passwordRef: MASTER_REF", "passwordSecret: \"app.sops.yaml#vault.master\"", StringComparison.Ordinal);

        // Act
        var result = await f.Run("apply", declaration);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ShouldBeRefusedBeforeContact(f, "master password could not be read");
    }

    [Fact]
    public async Task A_pbkdf2_account_is_accepted_with_the_documented_default_rounds()
    {
        // Arrange
        using var f = new VaultwardenFixture();

        // Act
        var declaration = VaultwardenFixture.Declaration.Replace("kdf: {type: argon2id, iterations: 2, memoryMiB: 16, parallelism: 1}", "kdf: {type: pbkdf2, iterations: 100000}", StringComparison.Ordinal);
        var applyRun = await f.Run("apply", declaration);

        // Assert
        applyRun.ShouldNotLeakSecrets();
        applyRun.ShouldNotHaveWrittenUnlessApplying();
        applyRun.ExitCode.ShouldBe(0);
        f.Server.Account!["kdf"]!.GetValue<int>().ShouldBe(0);
        f.Server.Account["kdfIterations"]!.GetValue<int>().ShouldBe(100_000);
    }
}
