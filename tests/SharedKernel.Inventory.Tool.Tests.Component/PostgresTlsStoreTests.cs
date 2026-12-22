namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that a minted certificate and private key can be kept as two keys of one encrypted file, in one replacement, and never printed.</summary>
public sealed class PostgresTlsStoreTests
{
    private const string Certificate = "secrets/pg.sops.yaml#postgres.certificate";
    private const string Key = "secrets/pg.sops.yaml#postgres.key";

    [Fact]
    public async Task Both_halves_are_stored_in_one_file_read_back_and_the_rest_of_the_file_is_kept()
    {
        // Arrange
        using var store = new CustodyStore();
        using var f = new PostgresTlsFixture();
        store.Write("secrets/pg.sops.yaml", "postgres:\n  other: kept\n");
        store.Write("credentials.yml", "version: 1\n");

        // Act
        var result = await f.MintInto(store, "--store-certificate", Certificate, "--store-key", Key);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("stored the certificate", StringComparison.Ordinal);
        var file = await File.ReadAllTextAsync(Path.Join(store.Root, "secrets/pg.sops.yaml"), TestContext.Current.CancellationToken);
        file.ShouldContain("BEGIN CERTIFICATE", StringComparison.Ordinal);
        file.ShouldContain("kept", StringComparison.Ordinal);
        store.Sops.Set.ShouldBe([Certificate, Key]);
        result.Output.ShouldContain("pinned", StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task The_store_and_the_directory_can_both_receive_the_pair()
    {
        // Arrange
        using var store = InventoryCustodyStores.WithEmptyPostgresSecrets();
        using var f = new PostgresTlsFixture();

        // Act
        var result = await f.MintInto(store, "--output", f.PathOf("out"), "--store-certificate", Certificate, "--store-key", Key);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        var file = await File.ReadAllTextAsync(Path.Join(store.Root, "secrets/pg.sops.yaml"), TestContext.Current.CancellationToken);
        file.ShouldContain("BEGIN CERTIFICATE", StringComparison.Ordinal);
        f.Text("out/server.crt").ShouldContain("BEGIN CERTIFICATE", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("nothing", "Give --output, the two --store options or both.")]
    [InlineData("half", "Give both the certificate and the private key option, in the same encrypted file.")]
    [InlineData("two-files", "The certificate and private key options are '<file>#<key path>' of one file")]
    [InlineData("same-key", "The certificate and private key options are '<file>#<key path>' of one file")]
    [InlineData("missing-file", "The encrypted file to store into does not exist; create it with the secrets tool first.")]
    [InlineData("no-custody", "--store-certificate needs --credentials, whose directory is the site store.")]
    public async Task An_unusable_destination_stops_the_command_before_anything_is_minted_or_written(string flaw, string message)
    {
        // Arrange
        using var store = InventoryCustodyStores.WithEmptyPostgresSecrets();
        using var f = new PostgresTlsFixture();
        string[] destination = flaw switch
        {
            "nothing" => [],
            "half" => ["--store-key", Key],
            "two-files" => ["--store-certificate", Certificate, "--store-key", "secrets/other.sops.yaml#postgres.key"],
            "same-key" => ["--store-certificate", Certificate, "--store-key", Certificate],
            "missing-file" => ["--store-certificate", "secrets/none.sops.yaml#a", "--store-key", "secrets/none.sops.yaml#b"],
            _ => ["--store-certificate", Certificate, "--store-key", Key],
        };

        // Act
        var result = flaw == "no-custody" ? await f.MintWithoutCredentials(destination) : await f.MintInto(store, destination);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain(message, StringComparison.Ordinal);
        store.Sops.Set.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_file_that_changes_while_the_pair_is_set_keeps_the_other_writers_version_and_the_directory_stays_empty()
    {
        // Arrange
        using var store = InventoryCustodyStores.WithEmptyPostgresSecrets();
        using var f = new PostgresTlsFixture();
        var path = Path.Join(store.Root, "secrets/pg.sops.yaml");
        store.Sops.WhileSetting = () => File.WriteAllText(path, "changed: elsewhere\n");

        var result = await f.MintInto(store, "--output", f.PathOf("out"), "--store-certificate", Certificate, "--store-key", Key);
        result.ShouldNotLeakSecrets();

        // Act
        var current = await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("Minting stopped: The encrypted file changed or could not be replaced; nothing was stored. Nothing was written to the output directory; mint again.", StringComparison.Ordinal);
        current.ShouldBe("changed: elsewhere\n");
        Directory.Exists(f.PathOf("out")).ShouldBeFalse();
    }

    [Fact]
    public async Task A_stored_pair_is_verified_without_writing_it_to_disk_and_a_half_entered_pair_fails()
    {
        // Arrange
        using var store = InventoryCustodyStores.WithEmptyPostgresSecrets();
        using var f = new PostgresTlsFixture();

        // Act, Assert
        var minted = await f.MintInto(store, "--store-certificate", Certificate, "--store-key", Key);
        minted.ShouldNotLeakSecrets();
        minted.ExitCode.ShouldBe(0);

        var whole = await f.VerifyFromStore(store, "--from-store-certificate", Certificate, "--from-store-key", Key);
        whole.ShouldNotLeakSecrets();
        store.Write("secrets/pg.sops.yaml", "postgres:\n  certificate: \"\"\n");
        var half = await f.VerifyFromStore(store, "--from-store-certificate", Certificate, "--from-store-key", Key);
        half.ShouldNotLeakSecrets();

        whole.ExitCode.ShouldBe(0, whole.Output);
        whole.Output.ShouldContain("consistent", StringComparison.Ordinal);
        half.ExitCode.ShouldBe(1);
        half.Output.ShouldContain("half-entered TLS pair: the certificate is missing from the store; enter BOTH halves", StringComparison.Ordinal);
        Directory.GetFiles(f.PathOf("."), "server.*", SearchOption.AllDirectories).ShouldBeEmpty();
        store.Write("secrets/pg.sops.yaml", "postgres:\n  certificate: fixture-only\n");
        var keyless = await f.VerifyFromStore(store, "--from-store-certificate", Certificate, "--from-store-key", Key);
        keyless.ShouldNotLeakSecrets();
        keyless.Output.ShouldContain("half-entered TLS pair: the private key is missing from the store; enter BOTH halves", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("both", "Give --material or the two --from-store options, not both and not neither.")]
    [InlineData("neither", "Give --material or the two --from-store options, not both and not neither.")]
    [InlineData("one-option", "Give both")]
    public async Task Verify_needs_exactly_one_source(string flaw, string message)
    {
        // Arrange
        using var store = new CustodyStore();
        using var f = new PostgresTlsFixture();
        store.Write("credentials.yml", "version: 1\n");
        string[] source = flaw switch
        {
            "both" => ["--material", f.PathOf("m"), "--from-store-certificate", Certificate, "--from-store-key", Key],
            "neither" => [],
            _ => ["--from-store-key", Key],
        };

        // Act
        var result = await f.VerifyFromStore(store, source);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain(message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_stored_pair_cannot_be_verified_without_the_credentials_options()
    {
        // Arrange
        using var f = new PostgresTlsFixture();

        // Act
        var result = await f.VerifyWithoutCredentials("--from-store-certificate", Certificate, "--from-store-key", Key);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("--from-store-certificate needs --credentials, whose directory is the site store.", StringComparison.Ordinal);
    }
}
