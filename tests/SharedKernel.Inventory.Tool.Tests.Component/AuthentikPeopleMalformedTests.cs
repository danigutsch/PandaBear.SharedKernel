namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that answers outside the documented shape fail the run or are read conservatively, and are never trusted.</summary>
public sealed class AuthentikPeopleMalformedTests
{
    private const string Totp = "authentik_stages_authenticator_totp.totpdevice";

    [Theory]
    [InlineData("""{"pagination":{"next":0},"results":[{"pk":1}]}""")]
    [InlineData("""{"pagination":{"next":0},"results":[{"username":"x"}]}""")]
    [InlineData("""{"pagination":{"next":0},"results":[{"pk":"one","username":"x"}]}""")]
    public async Task A_user_without_a_key_or_a_username_fails_the_run(string listing)
    {
        // Arrange
        using var f = new AuthentikPeopleFixture();
        f.Server.Overrides["GET core/users"] = listing;

        // Act
        var result = await f.Run("plan");

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("did not confirm the declared state", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_sparse_user_is_read_as_inactive_unprivileged_and_without_groups()
    {
        // Arrange
        using var f = new AuthentikPeopleFixture();
        f.Server.Overrides["GET core/users"] = """{"pagination":{"next":0},"results":[{"pk":5,"username":"x","is_active":"yes","groups_obj":{}}]}""";

        // Act
        var result = await f.Run("plan");

        // Assert
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("NOTE x: account is not declared (left alone)", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_device_without_a_confirmed_flag_or_a_numeric_owner_never_satisfies_the_gate()
    {
        // Arrange
        using var f = new AuthentikPeopleFixture();
        f.SeedConverged();
        f.Server.Overrides["GET authenticators/admin/totp"] = """{"pagination":{"next":0},"results":[{"user":"abc"},{"user":null,"confirmed":"yes"}]}""";

        // Act
        var result = await f.Run("verify", extra: ["--require-admin-mfa"]);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("DRIFT alice: admins member without a confirmed second factor", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_device_listing_that_is_not_an_array_fails_the_reset()
    {
        // Arrange
        using var f = new AuthentikPeopleFixture();
        f.SeedConverged();
        f.Server.Overrides["GET authenticators/admin/all"] = "{}";

        // Act
        var result = await f.Run("mfa-reset", extra: ["--person", "alice", "--ack"]);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("did not confirm the declared state", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_device_without_a_class_is_unknown_and_a_sparse_known_device_is_described_with_defaults()
    {
        // Arrange
        using var f = new AuthentikPeopleFixture();
        f.SeedConverged();
        f.Server.Overrides["GET authenticators/admin/all"] = $$"""[{"name":"x"}]""";

        // Act
        var unknown = await f.Run("mfa-reset", extra: ["--person", "bob"]);

        // Assert
        unknown.ExitCode.ShouldBe(2);
        unknown.Output.ShouldContain("unknown authenticator class unknown", StringComparison.Ordinal);
        f.Server.Overrides["GET authenticators/admin/all"] = $$"""[{"pk":7,"meta_model_name":"{{Totp}}"}]""";
        var bob = f.Server.UserKey("bob");
        f.Server.Overrides["GET authenticators/admin/totp"] = """{"pagination":{"next":0},"results":[{"pk":7,"user":{"pk":""" + bob + """}}]}""";
        var described = await f.Run("mfa-reset", extra: ["--person", "bob"]);
        described.ExitCode.ShouldBe(0, described.Output);
        described.Output.ShouldContain("- totp \"(unnamed)\" (created -)", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_paper_code_set_without_codes_or_an_owner_is_counted_as_empty()
    {
        // Arrange
        using var f = new AuthentikPeopleFixture();
        f.SeedConverged();
        f.Server.Overrides["GET authenticators/admin/static"] = """{"pagination":{"next":0},"results":[{"pk":1},{"pk":2},{}]}""";
        f.Server.Overrides["GET authenticators/admin/static/1"] = """{"user":null}""";
        f.Server.Overrides["GET authenticators/admin/static/2"] = """{"user":{"pk":1},"token_set":[{"token":null},{"token":"  "}]}""";
        f.Server.Overrides["GET authenticators/admin/static/"] = """{}""";
        f.Server.AddDevice("totp", "alice");

        // Act
        var result = await f.Run("posture");

        // Assert
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("? has no paper code left", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_create_answer_without_a_key_fails_the_run()
    {
        // Arrange
        using var f = new AuthentikPeopleFixture();
        f.Server.Overrides["POST core/users"] = "{}";

        // Act
        var result = await f.Run("apply", extra: ["--links-file", f.PathOf("links.txt")]);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("did not confirm the declared state", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_empty_answer_to_an_update_is_accepted()
    {
        // Arrange
        using var f = new AuthentikPeopleFixture();
        f.Server.AddUser("alice", "Old Name", "alice@example.test", ["family", "admins"]);
        f.Server.AddUser("bob", "Bob Example", "bob@example.test", ["family"]);
        f.Server.Overrides["PATCH core/users/" + f.Server.UserKey("alice")] = string.Empty;

        // Act
        var result = await f.Run("apply");

        // Assert
        result.ExitCode.ShouldBe(1, result.Output);
        result.Output.ShouldContain("OK alice: updated name", StringComparison.Ordinal);
    }
}
