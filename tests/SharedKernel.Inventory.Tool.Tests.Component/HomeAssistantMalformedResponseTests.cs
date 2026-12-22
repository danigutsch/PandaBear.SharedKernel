namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that incomplete, refused or oversized appliance answers stop the account and camera commands without a partial change.</summary>
public sealed class HomeAssistantMalformedResponseTests
{
    private const string Entries = "GET /api/config/config_entries/entry";
    private const string Start = "POST /api/config/config_entries/flow";
    private const string Finish = "POST /api/config/config_entries/flow/abc123";

    [Theory]
    [InlineData("{}")]
    [InlineData("""[{"username":"alex"}]""")]
    [InlineData("""[{"id":""}]""")]
    [InlineData("""["text"]""")]
    [InlineData("""[{"id":5}]""")]
    [InlineData("""[{"id":{}}]""")]
    public async Task An_unusable_account_listing_stops_before_any_write(string listing)
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        f.Appliance.Listing = System.Text.Json.Nodes.JsonNode.Parse(listing);

        // Act, Assert
        var applyRun = await f.Run("accounts", "apply");
        applyRun.ShouldNotLeakSecrets();
        applyRun.ShouldHaveRevokedEveryGrant();
        applyRun.ExitCode.ShouldBe(2);
        f.Appliance.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task Accounts_with_unexpected_field_types_are_read_as_having_no_login_or_group()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        f.Appliance.Listing = System.Text.Json.Nodes.JsonNode.Parse("""[{"id":"a","username":5,"group_ids":"none","is_owner":"yes"},{"id":"b","username":"","group_ids":[1,"x"]}]""");

        // Act
        var result = await f.Run("accounts", "plan");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldHaveRevokedEveryGrant();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("create: alex", StringComparison.Ordinal);
        result.Output.ShouldContain("create: blake", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_creation_without_an_account_identifier_stops_before_a_credential_is_sent()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        f.Appliance.MalformedCreate = true;

        // Act, Assert
        var applyRun = await f.Run("accounts", "apply");
        applyRun.ShouldNotLeakSecrets();
        applyRun.ShouldHaveRevokedEveryGrant();
        applyRun.ExitCode.ShouldBe(2);
        f.Appliance.Writes.ShouldBe(["config/auth/create"]);
    }

    [Fact]
    public async Task An_empty_credential_is_treated_as_missing()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        f.Secrets["PERSON_ALEX"] = string.Empty;

        // Act, Assert
        var applyRun = await f.Run("accounts", "apply");
        applyRun.ShouldNotLeakSecrets();
        applyRun.ShouldHaveRevokedEveryGrant();
        applyRun.ExitCode.ShouldBe(2);
        f.Appliance.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_socket_that_rejects_the_grant_ends_the_run()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        f.Appliance.RejectSocket = true;

        // Act, Assert
        var planRun = await f.Run("accounts", "plan");
        planRun.ShouldNotLeakSecrets();
        planRun.ShouldHaveRevokedEveryGrant();
        planRun.ExitCode.ShouldBe(2);
    }

    [Fact]
    public async Task An_account_that_is_not_the_owner_cannot_reconcile_anyone()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        f.Appliance.Add("carol", FakeHomeAssistant.OwnerPassword);
        var people = HomeAssistantApplianceFixture.People.Replace("alex", "dana", StringComparison.Ordinal);

        // Act
        var declaration = f.Declaration(people).Replace("username: emergency", "username: carol", StringComparison.Ordinal);
        var applyRun = await f.Run("accounts", "apply", declaration, reset: true);

        // Assert
        applyRun.ShouldNotLeakSecrets();
        applyRun.ShouldHaveRevokedEveryGrant();
        applyRun.ExitCode.ShouldBe(2);
        f.Appliance.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_dropped_connection_after_the_listing_still_reports_the_plan()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        f.Appliance.DropAfter = "config/auth/list";

        // Act, Assert
        var planRun = await f.Run("accounts", "plan");
        planRun.ShouldNotLeakSecrets();
        planRun.ShouldHaveRevokedEveryGrant();
        planRun.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task The_process_environment_supplies_credentials_when_no_reader_is_injected()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture { UseEnvironment = true };
        using var owner = new ScopedEnvironmentVariable("SHAREDKERNEL_TEST_HA_ADMIN", FakeHomeAssistant.AdministratorPassword);

        // Act
        var declaration = f.Declaration().Replace("ADMIN_CREDENTIAL", "SHAREDKERNEL_TEST_HA_ADMIN", StringComparison.Ordinal);
        var planRun = await f.Run("accounts", "plan", declaration);

        // Assert
        planRun.ShouldNotLeakSecrets();
        planRun.ShouldHaveRevokedEveryGrant();
        planRun.ExitCode.ShouldBe(0);
    }

    [Theory]
    [InlineData(Entries, 200, "{}")]
    [InlineData(Entries, 500, "{}")]
    [InlineData(Entries, 200, "null")]
    public async Task An_unusable_entry_listing_stops_before_a_flow_starts(string route, int status, string body)
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        f.Appliance.Replacements[route] = (status, body);

        // Act, Assert
        var applyRun = await f.Run("camera", "apply");
        applyRun.ShouldNotLeakSecrets();
        applyRun.ShouldHaveRevokedEveryGrant();
        applyRun.ExitCode.ShouldBe(2);
        f.Appliance.Requests.ShouldNotContain(static request => request.StartsWith("POST /api/config", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_oversized_answer_is_refused()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        f.Appliance.Replacements[Entries] = (200, "[" + new string(' ', 1_100_000) + "]");

        // Act, Assert
        var planRun = await f.Run("camera", "plan");
        planRun.ShouldNotLeakSecrets();
        planRun.ShouldHaveRevokedEveryGrant();
        planRun.ExitCode.ShouldBe(2);
    }

    [Fact]
    public async Task An_entry_without_a_title_does_not_count_as_the_camera()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        f.Appliance.Replacements[Entries] = (200, """[{"domain":"mjpeg"},"text"]""");

        // Act
        var result = await f.Run("camera", "plan");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldHaveRevokedEveryGrant();
        result.ExitCode.ShouldBe(0);
        result.Output.ShouldContain("create: camera entry", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(Start, """[]""")]
    [InlineData(Start, """{"type":"abort"}""")]
    [InlineData(Start, """{"type":"form","flow_id":"../escape"}""")]
    [InlineData(Start, """{"type":"form"}""")]
    [InlineData(Finish, """[]""")]
    public async Task An_unusable_flow_answer_creates_no_entry(string route, string body)
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        f.Appliance.Replacements[route] = (200, body);

        // Act, Assert
        var applyRun = await f.Run("camera", "apply");
        applyRun.ShouldNotLeakSecrets();
        applyRun.ShouldHaveRevokedEveryGrant();
        applyRun.ExitCode.ShouldBe(2);
        f.Appliance.Entries.ShouldBeEmpty();
    }
}
