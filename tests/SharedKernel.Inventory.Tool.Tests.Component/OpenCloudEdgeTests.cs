using System.Net;
using System.Text;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Covers the remaining shapes of declarations, answers and files that the commands must handle without echoing anything.</summary>
public sealed class OpenCloudEdgeTests
{
    [Fact]
    public void A_minted_token_never_renders_its_credential()
    {
        var minted = new OpenCloudMinted("secret-credential", "created", "expiry");

        minted.ToString().ShouldNotContain("secret-credential", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_declaration_with_a_byte_order_mark_is_read()
    {
        using var fixture = new OpenCloudFixture();
        var path = fixture.InDirectory("bom.yml");
        await File.WriteAllBytesAsync(path, [.. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes(OpenCloudFixture.Declaration)], TestContext.Current.CancellationToken);

        var result = await fixture.Run("token", "mint", "--site", path, "--user", "alice", "--output", fixture.InDirectory("bom.token"));

        result.Exit.ShouldBe(0, result.Error);
    }

    [Theory]
    [InlineData("90m")]
    [InlineData("1h")]
    public async Task An_expiry_in_minutes_or_hours_is_sent_as_declared(string expiry)
    {
        using var fixture = new OpenCloudFixture();

        var result = await fixture.Mint("alice", declaration: OpenCloudFixture.Declaration.Replace("expiry: 24h", "expiry: " + expiry, StringComparison.Ordinal));

        result.Exit.ShouldBe(0, result.Error);
        var post = fixture.Server.Requests.Where(request => request.Method == "POST").ShouldHaveSingleItem();
        post.Target.ShouldContain("expiry=" + expiry, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("1x")]
    [InlineData("-5h")]
    [InlineData("1.5h")]
    [InlineData("5")]
    public async Task An_expiry_in_another_unit_or_shape_is_refused(string expiry)
    {
        using var fixture = new OpenCloudFixture();

        await fixture.ShouldRefuse(OpenCloudFixture.Declaration.Replace("expiry: 24h", "expiry: " + expiry, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_mint_answer_without_dates_still_yields_the_token()
    {
        using var fixture = new OpenCloudFixture();
        fixture.Server.Overrides["POST /auth-app/tokens"] = (HttpStatusCode.OK, """{"token":"dateless-credential"}""");

        var result = await fixture.Mint("alice");

        result.Exit.ShouldBe(0, result.Error);
        var written = await File.ReadAllTextAsync(fixture.InDirectory("minted.token"), TestContext.Current.CancellationToken);
        written.ShouldBe("dateless-credential");
    }

    [Fact]
    public async Task A_sweep_whose_own_token_has_no_dates_cannot_be_told_apart_and_deletes_nothing()
    {
        using var fixture = new OpenCloudFixture();
        var other = fixture.Server.Issue("alice");
        fixture.Server.Overrides["POST /auth-app/tokens"] = (HttpStatusCode.OK, $$"""{"token":"{{other}}"}""");
        fixture.Server.Overrides["GET /auth-app/tokens as alice"] = (HttpStatusCode.OK, """[{"token":"id-1"}]""");

        var result = await fixture.Revoke("alice");

        result.Exit.ShouldBe(1);
        result.Error.ShouldContain("could not tell its own token", StringComparison.Ordinal);
        fixture.Server.Requests.ShouldNotContain(request => request.Method == "DELETE");
    }

    [Fact]
    public async Task A_lost_connection_when_the_sweep_lists_its_tokens_is_reported_as_possibly_incomplete()
    {
        using var fixture = new OpenCloudFixture();
        fixture.Server.Faults.Add("GET /auth-app/tokens as alice");

        var result = await fixture.Revoke("alice");

        result.Exit.ShouldBe(1);
        result.Error.ShouldContain("did not give an answer", StringComparison.Ordinal);
        result.Error.ShouldContain("INCOMPLETE", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("a:b", "30")]
    [InlineData("alice", "0")]
    [InlineData("alice", "NaN")]
    public async Task Revoke_refuses_an_invalid_account_or_timeout_before_any_command_or_request(string user, string timeout)
    {
        using var fixture = new OpenCloudFixture();

        var result = await fixture.Run("token", "revoke", "--site", await fixture.Write("token.yml", OpenCloudFixture.Declaration), "--user", user, "--timeout", timeout);

        result.Exit.ShouldBe(1);
        fixture.Switch.Steps.ShouldBeEmpty();
        fixture.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Revoke_needs_a_valid_declaration_and_an_administrator_token()
    {
        using var fixture = new OpenCloudFixture();
        var broken = await fixture.Run("token", "revoke", "--site", await fixture.Write("bad.yml", "version: 3\n"), "--user", "alice");
        fixture.Environment["OC_ADMIN_TOKEN"] = null;
        var unset = await fixture.Revoke("alice");

        broken.Exit.ShouldBe(1);
        unset.Exit.ShouldBe(1);
        fixture.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_oversized_graph_answer_does_not_name_the_account()
    {
        using var fixture = new OpenCloudRestoreFixture();
        fixture.Server.Overrides["GET /graph/v1.0/me"] = (HttpStatusCode.OK, new string('x', 4_300_000));

        var result = await fixture.Verify(fixture.Declaration());

        result.Exit.ShouldBe(1);
        result.Error.ShouldContain("was named ''", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_app_token_file_that_cannot_be_read_is_refused()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var fixture = new OpenCloudRestoreFixture();
        var path = await fixture.WritePrivate("write-only.token", "token");
        File.SetUnixFileMode(path, UnixFileMode.UserWrite);

        var result = await fixture.Verify(fixture.Declaration(token: path));

        result.Exit.ShouldBe(1);
        result.Error.ShouldContain("missing or unsafe", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("a\\u0001b")]
    [InlineData("trailing/")]
    [InlineData("./a")]
    public async Task A_sentinel_path_with_control_characters_empty_or_dot_segments_is_refused(string path)
    {
        using var fixture = new OpenCloudRestoreFixture();

        var result = await fixture.Verify(fixture.Declaration(files: $"  - path: \"{path}\"\n    sha256: {new string('0', 64)}"));

        result.Exit.ShouldBe(1);
        result.Error.ShouldContain("Invalid OpenCloud restore declaration", StringComparison.Ordinal);
    }

    [Fact]
    public async Task More_sentinels_than_the_limit_or_a_path_longer_than_it_are_refused()
    {
        using var fixture = new OpenCloudRestoreFixture();
        var many = string.Join('\n', Enumerable.Range(0, 65).Select(index => $"  - path: f{index}\n    sha256: {new string('0', 64)}"));
        var long_ = $"  - path: {new string('a', 513)}\n    sha256: {new string('0', 64)}";

        var tooMany = await fixture.Verify(fixture.Declaration(files: many));
        var tooLong = await fixture.Verify(fixture.Declaration(files: long_));

        tooMany.Exit.ShouldBe(1);
        tooLong.Exit.ShouldBe(1);
        fixture.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_roster_longer_than_the_limit_is_refused()
    {
        using var fixture = new OpenCloudFixture();
        var roster = string.Join(", ", Enumerable.Range(0, 257).Select(index => "user" + index));

        await fixture.ShouldRefuse(OpenCloudFixture.Declaration.Replace("[alice, bob]", "[" + roster + "]", StringComparison.Ordinal));
    }
}
