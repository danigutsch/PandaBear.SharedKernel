using System.Net;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves what is pushed, that the token stays out of every URL and transcript, and that the exit code reports delivery only.</summary>
public sealed class HeartbeatTests
{
    [Fact]
    public async Task The_controller_heartbeat_is_a_success_on_the_controller_endpoint()
    {
        // Arrange
        using var fixture = new HeartbeatFixture();

        // Act
        var result = await fixture.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(0, result.Error);
        result.Report!["Ok"]!.GetValue<bool>().ShouldBeTrue();
        result.Report["ObservedAt"]!.GetValue<double>().ShouldBe(1_800_000_000);
        result.Report.ContainsKey("Error").ShouldBeFalse();
        fixture.Server.Results.ShouldBe(new Dictionary<string, bool> { ["recovery_vaultwarden-controller"] = true });
    }

    [Theory]
    [InlineData("success", true)]
    [InlineData("failure", false)]
    public async Task A_result_is_pushed_to_the_result_endpoint_with_its_outcome(string outcome, bool success)
    {
        // Arrange
        using var fixture = new HeartbeatFixture();

        // Act
        var result = await fixture.Run("authentik", outcome);

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(0, result.Error);
        fixture.Server.Results.ShouldBe(new Dictionary<string, bool> { ["recovery_authentik-result"] = success });
    }

    [Fact]
    public async Task The_request_is_an_empty_post_with_the_bearer_in_the_header_and_nothing_secret_in_the_URL()
    {
        // Arrange
        using var fixture = new HeartbeatFixture();

        // Act
        var vaultwardenRun = await fixture.Run("vaultwarden", "success");
        vaultwardenRun.ShouldNotLeakSecrets();

        // Assert
        var request = fixture.Server.Requests.ShouldHaveSingleItem();
        request.Method.ShouldBe("POST");
        request.Url.ShouldBe("https://status.example.test/api/v1/endpoints/recovery_vaultwarden-result/external?success=true");
        request.Authorization.ShouldBe("Bearer " + FakeGatus.Token);
        request.ContentLength.ShouldBe(0);
        request.Url.ShouldNotContain(FakeGatus.Token, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_wrong_token_is_refused_and_reported_as_undelivered_with_no_error_text()
    {
        // Arrange
        using var fixture = new HeartbeatFixture();

        // Act
        var result = await fixture.Run("vaultwarden", "failure", "wrong-token-0123456789abcdefghijklmnopqrstuv");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldReportNotOk();
        result.Report!["Error"]!.GetValue<string>().ShouldBe("delivery_unproven");
        fixture.Server.Results.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(HttpStatusCode.Found)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.MovedPermanently)]
    public async Task Anything_but_a_two_hundred_class_answer_is_unproven_and_a_redirect_is_not_followed(HttpStatusCode answer)
    {
        // Arrange
        using var fixture = new HeartbeatFixture { Server = { Answer = answer } };

        // Act
        var result = await fixture.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldBeUnprovenDelivery();
        fixture.Server.Requests.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task A_delivered_failure_result_exits_zero_because_the_exit_code_reports_delivery_only()
    {
        // Arrange
        using var fixture = new HeartbeatFixture();

        // Act
        var result = await fixture.Run("vaultwarden", "failure");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(0);
        fixture.Server.Results["recovery_vaultwarden-result"].ShouldBeFalse();
    }

    [Fact]
    public async Task A_transport_failure_is_unproven_and_prints_nothing_from_the_exception()
    {
        // Arrange
        using var fixture = new HeartbeatFixture { Server = { Fault = true } };

        // Act
        var result = await fixture.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldReportNotOk();
        result.Error.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_request_that_does_not_finish_in_time_is_unproven()
    {
        // Arrange
        using var fixture = new HeartbeatFixture { Deadline = TimeSpan.FromMilliseconds(100), Server = { Hang = true } };

        // Act
        var result = await fixture.Run();

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldBeUnprovenDelivery();
    }

    [Theory]
    [InlineData("opencloud")]
    [InlineData("vaultwarden/../x")]
    public async Task A_service_that_is_not_declared_sends_nothing(string service)
    {
        // Arrange
        using var fixture = new HeartbeatFixture();

        // Act
        var result = await fixture.Run(service);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldReportNotOk();
        fixture.Server.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("CHANGE_ME")]
    [InlineData("short-token")]
    [InlineData("gatus-fixture-token-0123456789abcdefghij\r\nX-Injected: 1")]
    [InlineData("gatus-fixture-token-0123456789abcdefgh ij")]
    public async Task A_missing_placeholder_or_malformed_token_sends_nothing(string? token)
    {
        // Arrange
        using var fixture = new HeartbeatFixture();

        // Act
        var result = await fixture.Run(token: token);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldBeUnprovenDelivery();
        fixture.Server.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("abcdefghijklmnopqrstuvwxyz0123456789._~+/=-")]
    [InlineData("ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789.__~~++//==--")]
    public async Task Every_character_of_the_token_alphabet_is_sent(string token)
    {
        // Arrange
        using var fixture = new HeartbeatFixture();

        // Act
        var result = await fixture.Run(token: token);

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(2);
        fixture.Server.Requests.ShouldHaveSingleItem().Authorization.ShouldBe("Bearer " + token);
    }

    [Theory]
    [InlineData("gatus-fixture-token-0123456789abcdef!")]
    [InlineData("gatus-fixture-token-0123456789abcdef@")]
    [InlineData("gatus-fixture-token-0123456789abcdef:")]
    [InlineData("gatus-fixture-token-0123456789abcdef,")]
    [InlineData("gatus-fixture-token-0123456789abcdef\"")]
    [InlineData("gatus-fixture-token-0123456789abcdefé")]
    public async Task A_character_outside_the_token_alphabet_sends_nothing(string token)
    {
        // Arrange
        using var fixture = new HeartbeatFixture();

        // Act
        var result = await fixture.Run(token: token);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldRefuseWithoutSending(fixture);
    }

    [Fact]
    public async Task A_token_of_more_than_256_characters_sends_nothing()
    {
        // Arrange
        using var fixture = new HeartbeatFixture();

        // Act
        var result = await fixture.Run(token: new string('a', 257));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldRefuseWithoutSending(fixture);
    }

    [Fact]
    public async Task An_unknown_result_value_is_refused_by_the_command_line()
    {
        // Arrange
        using var fixture = new HeartbeatFixture();

        // Act
        var result = await fixture.Run(result: "maybe");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldNotBe(0);
        fixture.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_custom_group_is_part_of_the_endpoint_key()
    {
        // Arrange
        using var fixture = new HeartbeatFixture();

        // Act
        var result = await fixture.Run(declaration: HeartbeatFixture.Declaration.Replace("group: recovery", "group: standby-recovery", StringComparison.Ordinal));

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(0, result.Error);
        fixture.Server.Results.Keys.ShouldHaveSingleItem().ShouldBe("standby-recovery_vaultwarden-controller");
    }
}
