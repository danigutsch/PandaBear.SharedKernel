using System.Net;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that each device is its own read-only user on each declared server, that the drill reader works, and that anonymous visitors are refused.</summary>
public sealed class NtfyDeviceVerifyTests
{
    [Fact]
    public async Task A_healthy_site_passes_with_reads_only()
    {
        // Arrange
        using var f = new NtfyFixture();

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("OK phone-one @ primary, standby: own user, reads primary/alerts, standby/alerts", StringComparison.Ordinal);
        result.Output.ShouldContain("OK tablet-two @ primary: own user, reads primary/alerts", StringComparison.Ordinal);
        result.Output.ShouldContain("OK drill-reader @ standby (drill reader): reads alerts", StringComparison.Ordinal);
        result.Output.ShouldContain("OK anonymous @ primary: refused on alerts", StringComparison.Ordinal);
        result.Output.ShouldContain("OK anonymous @ standby: refused on alerts", StringComparison.Ordinal);
        f.Primary.Requests.Concat(f.Standby.Requests).Select(static request => request.Method).Distinct().ShouldBe(["GET"]);
        f.Primary.Requests.Select(static r => r.Path).ShouldBe(["/v1/account", "/alerts/auth", "/v1/account", "/alerts/auth", "/alerts/auth"]);
        f.Standby.Requests.Select(static r => r.Path).ShouldBe(["/v1/account", "/alerts/auth", "/alerts/auth", "/alerts/auth"]);
    }

    [Fact]
    public async Task A_missing_user_names_the_device_and_the_cause()
    {
        // Arrange
        using var f = new NtfyFixture();
        f.Standby.RemoveUser("phone-one");

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL phone-one @ standby: /v1/account -> 401 unauthorized: the user does not exist or the credential is rejected", StringComparison.Ordinal);
        result.Output.ShouldContain("OK tablet-two @ primary", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_wrong_password_fails_once_and_skips_the_reads_that_would_spend_the_rate_limit()
    {
        // Arrange
        using var f = new NtfyFixture();
        f.Primary.ChangePassword("tablet-two", "wrong-secret");

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL tablet-two @ primary: /v1/account -> 401", StringComparison.Ordinal);
        f.Primary.Requests.Count(static r => r.Credentialed).ShouldBe(3);
    }

    [Fact]
    public async Task A_user_without_a_read_grant_is_reported_as_forbidden_on_the_topic()
    {
        // Arrange
        using var f = new NtfyFixture();
        f.Primary.Revoke("tablet-two", NtfyFixture.Topic);

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL tablet-two @ primary: cannot read alerts -> 403 forbidden: authenticated, but without a read grant", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_missing_drill_reader_on_the_standby_is_reported_and_the_primary_is_unaffected()
    {
        // Arrange
        using var f = new NtfyFixture();
        f.Standby.RemoveUser("drill-reader");

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL drill-reader @ standby: cannot read alerts -> 401", StringComparison.Ordinal);
        result.Output.ShouldContain("OK phone-one @ primary, standby", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_open_topic_is_reported_and_closing_it_passes_again()
    {
        // Arrange
        using var f = new NtfyFixture();
        f.Standby.Open(NtfyFixture.Topic);

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL anonymous @ standby: can read alerts; default access is not deny-all", StringComparison.Ordinal);
        f.Standby.Close(NtfyFixture.Topic);
        var smokeRun = await f.Run();
        smokeRun.ShouldNotLeakSecrets();
        smokeRun.ShouldNotHaveWrittenUnlessApplying();
        smokeRun.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task A_credential_that_authenticates_as_somebody_else_or_as_an_admin_is_refused()
    {
        // Arrange
        using var f = new NtfyFixture();
        f.Primary.ReportedUser = "someone-else";

        // Act
        var other = await f.Run();

        // Assert
        other.ShouldNotLeakSecrets();
        other.ShouldNotHaveWrittenUnlessApplying();
        other.ExitCode.ShouldBe(1);
        other.Output.ShouldContain("FAIL phone-one @ primary: the credential authenticates as 'someone-else', not 'phone-one'", StringComparison.Ordinal);

        f.Primary.ReportedUser = null;
        f.Primary.AddUser("tablet-two", NtfyFixture.TabletPassword, "admin");
        var admin = await f.Run();
        admin.ShouldNotLeakSecrets();
        admin.ShouldNotHaveWrittenUnlessApplying();
        admin.ExitCode.ShouldBe(1);
        admin.Output.ShouldContain("FAIL tablet-two @ primary: role is 'admin', not 'user'", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"username":5,"role":"user"}""")]
    [InlineData("""{"username":"","role":"user"}""")]
    [InlineData("""{"username":"*","role":"anonymous"}""")]
    public async Task An_account_answer_whose_user_name_is_not_usable_is_the_anonymous_identity(string body)
    {
        // Arrange
        using var f = new NtfyFixture();
        f.Primary.Body = body;

        // Act, Assert
        var smokeRun = await f.Run();
        smokeRun.ShouldNotLeakSecrets();
        smokeRun.ShouldNotHaveWrittenUnlessApplying();
        smokeRun.Output.ShouldContain("authenticates as '(anonymous)'", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_account_answer_without_a_user_name_is_the_anonymous_identity()
    {
        // Arrange
        using var f = new NtfyFixture();
        f.Primary.Body = """{"role":"anonymous"}""";

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("authenticates as '(anonymous)'", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("<html>login</html>")]
    [InlineData("[1]")]
    public async Task A_success_that_is_not_an_ntfy_document_proves_nothing(string body)
    {
        // Arrange
        using var f = new NtfyFixture();
        f.Standby.Body = body;

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("the answer is not an ntfy account document", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_authorization_answer_that_does_not_report_success_proves_nothing()
    {
        // Arrange
        using var f = new NtfyFixture();
        f.Primary.AddUser("tablet-two", NtfyFixture.TabletPassword);
        f.Primary.Body = """{"username":"tablet-two","role":"user","success":false}""";

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("the answer is not an ntfy authorization document", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests, "429: ntfy is rate-limiting authentication failures, so the answer is UNKNOWN")]
    [InlineData(HttpStatusCode.Found, "HTTP 302")]
    [InlineData(HttpStatusCode.ServiceUnavailable, "HTTP 503")]
    public async Task An_unusual_status_is_an_unproven_answer_and_is_never_followed(HttpStatusCode status, string expected)
    {
        // Arrange
        using var f = new NtfyFixture();
        f.Primary.Forced = status;

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain(expected, StringComparison.Ordinal);
        f.Primary.Requests.Count.ShouldBe(3);
    }

    [Fact]
    public async Task An_unreachable_server_is_not_a_healthy_one()
    {
        // Arrange
        using var f = new NtfyFixture();
        f.Primary.Refuse = true;

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("UNPROVEN tablet-two @ primary: /v1/account -> unreachable", StringComparison.Ordinal);
        result.Output.ShouldContain("OK drill-reader @ standby", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_server_that_never_answers_ends_at_the_deadline()
    {
        // Arrange
        using var f = new NtfyFixture();
        f.Standby.Hang = true;

        // Act
        var result = await f.Run(timeout: "0.2");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("UNPROVEN drill-reader @ standby: cannot read alerts -> unreachable", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_oversized_answer_proves_nothing()
    {
        // Arrange
        using var f = new NtfyFixture();
        f.Primary.Body = "{\"role\":\"user\",\"padding\":\"" + new string('x', 70_000) + "\"}";

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("UNPROVEN phone-one @ primary", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_device_without_its_password_is_reported_without_a_request_and_the_others_still_run()
    {
        // Arrange
        using var f = new NtfyFixture();
        f.Secrets.Remove("TABLET_TWO_REF");
        f.Secrets["DRILL_REF"] = string.Empty;

        // Act
        var result = await f.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("UNPROVEN tablet-two: the password variable TABLET_TWO_REF is not set", StringComparison.Ordinal);
        result.Output.ShouldContain("UNPROVEN drill-reader: the password variable DRILL_REF is not set", StringComparison.Ordinal);
        result.Output.ShouldContain("OK phone-one @ primary, standby", StringComparison.Ordinal);
        f.Primary.Requests.Count(static r => r.Credentialed).ShouldBe(2);
    }

    [Fact]
    public async Task A_site_without_a_standby_or_a_drill_reader_passes()
    {
        // Arrange
        using var f = new NtfyFixture();
        const string Minimal = """
            version: 1
            servers:
              primary: http://127.0.0.1:2586
            devices:
              - name: phone-one
                passwordRef: PHONE_ONE_REF
                reads:
                  - server: primary
                    topic: alerts
            """;

        // Act
        var result = await f.Run(Minimal);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(0, result.Output);
        f.Standby.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_absent_file_is_reported_without_its_path()
    {
        // Act
        var result = await InventoryCommandHarness.Invoke("ntfy", "devices", "verify", "--site", "/nonexistent/private-ntfy.yml");

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldNotContain("private-ntfy", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("NaN")]
    [InlineData("5000000")]
    public async Task An_unusable_deadline_is_refused_before_anything_is_read(string timeout)
    {
        // Arrange
        using var f = new NtfyFixture();

        // Act, Assert
        var smokeRun = await f.Run(timeout: timeout);
        smokeRun.ShouldNotLeakSecrets();
        smokeRun.ShouldNotHaveWrittenUnlessApplying();
        smokeRun.ExitCode.ShouldBe(2);
        f.ShouldHaveStartedNothing();
    }
}
