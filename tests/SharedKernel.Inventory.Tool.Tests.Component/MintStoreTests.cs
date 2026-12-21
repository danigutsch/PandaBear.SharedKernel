namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that a minted token can be kept in a key of the site's encrypted store, with the rest of the file intact, and that nothing is minted that cannot be kept.</summary>
public sealed class MintStoreTests
{
    private const string Reference = "secrets/app.sops.yaml#service.metrics_token";
    private const string File = "service:\n  keep: kept-value\nother: kept-too\n";

    [Fact]
    public async Task A_minted_token_is_stored_in_the_named_key_and_read_back_and_the_rest_of_the_file_is_kept()
    {
        // Arrange
        using var store = new CustodyStore();
        using var fixture = new MetricsTokenFixture();
        store.Write("secrets/app.sops.yaml", File);
        store.Write("credentials.yml", "version: 1\n");

        // Act
        var result = await fixture.MintInto(store, "--store", Reference);

        // Assert
        result.Exit.ShouldBe(0, result.Error);
        result.Output.ShouldContain("written to the site store", StringComparison.Ordinal);
        var token = fixture.Server.Tokens.ShouldHaveSingleItem().Key;
        var stored = await System.IO.File.ReadAllTextAsync(Path.Join(store.Root, "secrets/app.sops.yaml"), TestContext.Current.CancellationToken);
        stored.ShouldContain(token, StringComparison.Ordinal);
        stored.ShouldContain("kept-value", StringComparison.Ordinal);
        stored.ShouldContain("kept-too", StringComparison.Ordinal);
        System.IO.File.Exists(fixture.Output).ShouldBeFalse();
        store.Sops.Set.ShouldHaveSingleItem().ShouldBe(Reference);
        store.Sops.Asked.ShouldHaveSingleItem().ShouldBe(Reference);
    }

    [Fact]
    public async Task Both_destinations_receive_the_same_token()
    {
        // Arrange
        using var store = new CustodyStore();
        using var fixture = new MetricsTokenFixture();
        store.Write("secrets/app.sops.yaml", File);
        store.Write("credentials.yml", "version: 1\n");

        // Act
        var result = await fixture.MintInto(store, "--store", Reference, "--output", fixture.Output);

        // Assert
        result.Exit.ShouldBe(0, result.Error);
        result.Output.ShouldContain("written to the output file and the site store", StringComparison.Ordinal);
        var written = await System.IO.File.ReadAllTextAsync(fixture.Output, TestContext.Current.CancellationToken);
        var stored = await System.IO.File.ReadAllTextAsync(Path.Join(store.Root, "secrets/app.sops.yaml"), TestContext.Current.CancellationToken);
        stored.ShouldContain(written, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("--output")]
    [InlineData("--store")]
    public async Task Without_a_usable_destination_nothing_is_minted(string malformed)
    {
        // Arrange
        using var store = new CustodyStore();
        using var fixture = new MetricsTokenFixture();
        store.Write("secrets/app.sops.yaml", File);
        store.Write("credentials.yml", "version: 1\n");
        string[] destination = malformed == "--output" ? [] : ["--store", "secrets/app.yaml#service.x"];

        // Act
        var result = await fixture.MintInto(store, destination);

        // Assert
        result.Exit.ShouldBe(2);
        var text = result.Output + result.Error;
        text.ShouldContain(malformed == "--output" ? "Give --output, --store or both." : "--store is '<file>#<key path>' with a file named '*.sops.yaml', '*.sops.yml' or '*.sops.json'.", StringComparison.Ordinal);
        fixture.Server.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("missing-file")]
    [InlineData("no-trial")]
    public async Task A_store_that_cannot_be_written_stops_the_command_before_anything_is_minted(string flaw)
    {
        // Arrange
        using var store = new CustodyStore();
        using var fixture = new MetricsTokenFixture();
        store.Write("credentials.yml", "version: 1\n");
        if (flaw != "missing-file")
        {
            store.Write("secrets/app.sops.yaml", File);
        }

        store.Sops.TrialFails = flaw == "no-trial";

        // Act
        var result = await fixture.MintInto(store, "--store", Reference);

        // Assert
        result.Exit.ShouldBe(2);
        result.Error.ShouldNotBeEmpty();
        fixture.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_store_without_the_credentials_option_stops_the_command_before_anything_is_minted()
    {
        // Arrange
        using var fixture = new MetricsTokenFixture();

        // Act
        var result = await fixture.MintWith("--store", Reference);

        // Assert
        result.Exit.ShouldBe(2);
        result.Error.ShouldContain("--store needs --credentials", StringComparison.Ordinal);
        fixture.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_file_that_changes_while_the_value_is_set_is_not_overwritten_and_the_minted_user_is_discarded()
    {
        // Arrange
        using var store = new CustodyStore();
        using var fixture = new MetricsTokenFixture();
        var path = Path.Join(store.Root, "secrets/app.sops.yaml");
        store.Write("secrets/app.sops.yaml", File);
        store.Write("credentials.yml", "version: 1\n");
        store.Sops.WhileSetting = () => System.IO.File.WriteAllText(path, "changed: by-someone-else\n");

        var result = await fixture.MintInto(store, "--store", Reference);

        // Act
        var current = await System.IO.File.ReadAllTextAsync(path, TestContext.Current.CancellationToken);

        // Assert
        result.Exit.ShouldBe(2);
        current.ShouldBe("changed: by-someone-else\n");
        fixture.Server.Tokens.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("set-fails")]
    [InlineData("corrupts")]
    public async Task A_value_that_cannot_be_set_or_does_not_read_back_is_reported_as_not_stored(string flaw)
    {
        // Arrange
        using var store = new CustodyStore();
        using var fixture = new MetricsTokenFixture();
        store.Write("secrets/app.sops.yaml", File);
        store.Write("credentials.yml", "version: 1\n");
        store.Sops.SetFails = flaw == "set-fails";
        store.Sops.Corrupts = flaw == "corrupts";

        // Act
        var result = await fixture.MintInto(store, "--store", Reference);

        // Assert
        result.Exit.ShouldBe(2);
        fixture.Server.Tokens.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_opencloud_mint_takes_the_same_destination_options_and_refuses_before_any_request()
    {
        // Arrange
        using var fixture = new OpenCloudFixture();
        var site = await fixture.Write("token.yml", OpenCloudFixture.Declaration);

        var neither = await fixture.Run("token", "mint", "--site", site, "--user", "alice");

        // Act
        var uncustodied = await fixture.Run("token", "mint", "--site", site, "--user", "alice", "--store", Reference);

        // Assert
        neither.Exit.ShouldBe(2);
        neither.Error.ShouldContain("Give --output, --store or both.", StringComparison.Ordinal);
        uncustodied.Exit.ShouldBe(2);
        uncustodied.Error.ShouldContain("--store needs --credentials", StringComparison.Ordinal);
        fixture.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_forgejo_runner_mint_takes_the_same_destination_options_and_refuses_before_any_request()
    {
        // Arrange
        using var forge = new ForgejoFixture();

        var neither = await forge.Run("runners", "mint", ForgejoDeclarations.WithRunners(), FakeForgejo.Token, arguments: ["--owner", "acme", "--name", "ci"]);

        // Act
        var uncustodied = await forge.Run("runners", "mint", ForgejoDeclarations.WithRunners(), FakeForgejo.Token, arguments: ["--owner", "acme", "--name", "ci", "--store", Reference]);

        // Assert
        neither.ExitCode.ShouldBe(2);
        neither.Output.ShouldContain("Give --output, --store or both.", StringComparison.Ordinal);
        uncustodied.ExitCode.ShouldBe(2);
        uncustodied.Output.ShouldContain("--store needs --credentials", StringComparison.Ordinal);
        forge.Forge.Runners.Named("org:acme", "ci").ShouldBeEmpty();
    }
}
