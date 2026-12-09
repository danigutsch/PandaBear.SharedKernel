namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that minting delivers the token to an owner-only file, never prints it, and keeps impersonation on only for the mint.</summary>
public sealed class OpenCloudMintTests
{
    [Fact]
    public async Task Mint_creates_a_token_for_the_account_writes_it_owner_only_and_turns_impersonation_back_off()
    {
        using var fixture = new OpenCloudFixture();

        var result = await fixture.Mint("alice");

        result.Exit.ShouldBe(0, result.Error);
        result.Output.ShouldContain("written to the output file", StringComparison.Ordinal);
        var token = fixture.Server.Tokens.ShouldHaveSingleItem();
        token.User.ShouldBe("alice");
        var written = await File.ReadAllTextAsync(fixture.InDirectory("minted.token"), TestContext.Current.CancellationToken);
        written.ShouldBe(token.Credential);
        fixture.Switch.Steps.ShouldBe(["apply on", "restart", "apply off", "restart"]);
        fixture.Server.Impersonation.ShouldBeFalse();
        var request = fixture.Server.Requests.Where(candidate => candidate.Method == "POST").ShouldHaveSingleItem();
        request.Target.ShouldContain("userName=alice", StringComparison.Ordinal);
        request.Target.ShouldContain("expiry=24h", StringComparison.Ordinal);
        request.Account.ShouldBe("admin");
        if (!OperatingSystem.IsWindows())
        {
            File.GetUnixFileMode(fixture.InDirectory("minted.token")).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }

    [Fact]
    public async Task Minting_twice_always_creates_another_token_and_never_replaces_the_first()
    {
        using var fixture = new OpenCloudFixture();

        var first = await fixture.Mint("alice", "first.token");
        var second = await fixture.Mint("alice", "second.token");

        first.Exit.ShouldBe(0, first.Error);
        second.Exit.ShouldBe(0, second.Error);
        fixture.Server.Held("alice").ShouldBe(2);
        var firstToken = await File.ReadAllTextAsync(fixture.InDirectory("first.token"), TestContext.Current.CancellationToken);
        var secondToken = await File.ReadAllTextAsync(fixture.InDirectory("second.token"), TestContext.Current.CancellationToken);
        firstToken.ShouldNotBe(secondToken);
    }

    [Fact]
    public async Task The_expiry_defaults_to_a_year_when_the_declaration_names_none()
    {
        using var fixture = new OpenCloudFixture();

        var result = await fixture.Mint("bob", declaration: OpenCloudFixture.Declaration.Replace("expiry: 24h\n", "", StringComparison.Ordinal));

        result.Exit.ShouldBe(0, result.Error);
        var post = fixture.Server.Requests.Where(request => request.Method == "POST").ShouldHaveSingleItem();
        post.Target.ShouldContain("expiry=8760h", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_existing_output_file_is_refused_before_any_command_or_request()
    {
        using var fixture = new OpenCloudFixture();
        var existing = await fixture.Write("minted.token", "kept");

        var result = await fixture.Mint("alice");

        result.Exit.ShouldBe(1);
        result.Error.ShouldContain("never replaced", StringComparison.Ordinal);
        var content = await File.ReadAllTextAsync(existing, TestContext.Current.CancellationToken);
        content.ShouldBe("kept");
        fixture.Switch.Steps.ShouldBeEmpty();
        fixture.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_output_in_a_missing_directory_is_refused_before_any_command_or_request()
    {
        using var fixture = new OpenCloudFixture();

        var result = await fixture.Mint("alice", Path.Join("missing", "minted.token"));

        result.Exit.ShouldBe(1);
        fixture.Switch.Steps.ShouldBeEmpty();
        fixture.Server.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("carol")]
    [InlineData("admin ")]
    [InlineData("a:b")]
    public async Task An_account_off_the_roster_is_refused_before_any_command_or_request(string user)
    {
        using var fixture = new OpenCloudFixture();

        var result = await fixture.Mint(user);

        result.Exit.ShouldBe(1);
        fixture.Switch.Steps.ShouldBeEmpty();
        fixture.Server.Requests.ShouldBeEmpty();
        File.Exists(fixture.InDirectory("minted.token")).ShouldBeFalse();
    }

    [Fact]
    public async Task A_missing_administrator_token_stops_before_any_command_or_request()
    {
        using var fixture = new OpenCloudFixture();
        fixture.Environment["OC_ADMIN_TOKEN"] = null;

        var result = await fixture.Mint("alice");

        result.Exit.ShouldBe(1);
        result.Error.ShouldContain("not set", StringComparison.Ordinal);
        fixture.Switch.Steps.ShouldBeEmpty();
        fixture.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_wrong_administrator_token_is_found_before_impersonation_is_turned_on()
    {
        using var fixture = new OpenCloudFixture();
        fixture.Environment["OC_ADMIN_TOKEN"] = "wrong";

        var result = await fixture.Mint("alice");

        result.Exit.ShouldBe(1);
        result.Error.ShouldContain("administrator credential was refused", StringComparison.Ordinal);
        fixture.Switch.Steps.ShouldBeEmpty();
        fixture.Server.Tokens.ShouldBeEmpty();
        File.Exists(fixture.InDirectory("minted.token")).ShouldBeFalse();
    }

    [Fact]
    public async Task A_declared_command_that_cannot_be_found_stops_before_any_request()
    {
        using var fixture = new OpenCloudFixture();

        var result = await fixture.Mint("alice", declaration: OpenCloudFixture.Declaration.Replace("[switchctl, restart]", "[absent, restart]", StringComparison.Ordinal));

        result.Exit.ShouldBe(1);
        result.Error.ShouldContain("cannot be found", StringComparison.Ordinal);
        fixture.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_absolute_switch_command_is_used_as_declared_without_a_search()
    {
        using var fixture = new OpenCloudFixture();
        // What counts as absolute differs by platform, so the path is built here and quoted for the declaration.
        var command = Path.Join(fixture.InDirectory("ops"), "switchctl");

        var result = await fixture.Mint("alice", declaration: OpenCloudFixture.Declaration.Replace("[switchctl, restart]", $"['{command}', restart]", StringComparison.Ordinal));

        result.Exit.ShouldBe(0, result.Error);
        fixture.Switch.Starts.Select(start => start.FileName).ShouldContain(command);
    }

    [Fact]
    public async Task The_administrator_credential_is_not_inherited_by_the_switch_commands()
    {
        using var fixture = new OpenCloudFixture();
        using var variable = new ScopedEnvironmentVariable("OC_ADMIN_TOKEN", "inherited secret");

        var result = await fixture.Mint("alice");

        result.Exit.ShouldBe(0, result.Error);
        fixture.Switch.Starts.ShouldNotBeEmpty();
        fixture.Switch.Starts.All(start => !start.Environment.ContainsKey("OC_ADMIN_TOKEN")).ShouldBeTrue();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    public async Task A_timeout_that_is_not_positive_and_finite_is_refused(double seconds)
    {
        using var fixture = new OpenCloudFixture();

        var result = await fixture.Run("token", "mint", "--site", await fixture.Write("token.yml", OpenCloudFixture.Declaration), "--user", "alice",
            "--output", fixture.InDirectory("minted.token"), "--timeout", seconds.ToString(System.Globalization.CultureInfo.InvariantCulture));

        result.Exit.ShouldBe(1);
        fixture.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_token_that_cannot_be_written_is_reported_as_lost_with_the_way_to_remove_it()
    {
        using var fixture = new OpenCloudFixture();
        var output = fixture.InDirectory("raced.token");
        fixture.Server.AfterMint = () => File.WriteAllText(output, "appeared during the mint");

        var result = await fixture.Mint("alice", "raced.token");

        result.Exit.ShouldBe(1);
        result.Error.ShouldContain("token revoke --user alice", StringComparison.Ordinal);
        var content = await File.ReadAllTextAsync(output, TestContext.Current.CancellationToken);
        content.ShouldBe("appeared during the mint");
        fixture.Server.Impersonation.ShouldBeFalse();
    }
}
