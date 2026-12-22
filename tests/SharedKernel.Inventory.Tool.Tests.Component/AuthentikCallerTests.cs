namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that every Authentik API command checks who the token belongs to and refuses a mismatching or wrongly privileged account before any other request.</summary>
public sealed class AuthentikCallerTests
{
    private const string Mismatch = "Refused: the Authentik token belongs to account 'someone-else', but the declaration names 'operator-example'. Nothing was changed.";
    private const string NotSuperuser = "Refused: Authentik account 'operator-example' is not a superuser, so its listings may be silently partial and this command infers absence from listings. Nothing was changed.";
    private const string Superuser = "Refused: Authentik account 'helper' is a superuser, but this command needs only delegated permissions (reset user password, add and remove group members, device permissions). Use a non-superuser account. Nothing was changed.";

    [Theory]
    [InlineData("plan")]
    [InlineData("verify")]
    [InlineData("apply")]
    [InlineData("posture")]
    public async Task A_people_operator_token_of_another_account_is_refused_before_any_other_request(string verb)
    {
        // Arrange
        using var f = new AuthentikPeopleFixture();
        f.Server.ReportedUsername = "someone-else";

        // Act
        var result = await f.Run(verb);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldRefuseCaller(Mismatch);
        f.Server.Requests.Select(static r => r.Method + " " + r.Path).ShouldBe(["GET /api/v3/core/users/me/"]);
    }

    [Theory]
    [InlineData("plan")]
    [InlineData("verify")]
    [InlineData("apply")]
    [InlineData("posture")]
    public async Task A_people_operator_who_is_not_a_superuser_is_refused_before_any_other_request(string verb)
    {
        // Arrange
        using var f = new AuthentikPeopleFixture();
        f.Server.ReportedSuperuser = false;

        // Act
        var result = await f.Run(verb);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldRefuseCaller(NotSuperuser);
        f.Server.Requests.Select(static r => r.Method + " " + r.Path).ShouldBe(["GET /api/v3/core/users/me/"]);
    }

    [Fact]
    public async Task Offboarding_by_a_non_superuser_operator_is_refused_without_a_write()
    {
        // Arrange
        using var f = AuthentikPeopleFixture.Converged();
        f.Server.ReportedSuperuser = false;

        // Act
        var result = await f.Run("offboard", extra: ["--person", "bob", "--ack"]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldRefuseCaller(NotSuperuser);
        f.Server.Writes.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("links")]
    [InlineData("mfa-reset")]
    public async Task A_delegated_command_signed_in_as_a_superuser_is_refused_without_a_write(string verb)
    {
        // Arrange
        using var f = AuthentikPeopleFixture.Converged();
        f.Server.ReportedSuperuser = true;

        // Act
        var result = await f.Run(verb, extra: verb == "links" ? ["--person", "alice", "--links-file", f.PathOf("links.txt")] : ["--person", "alice", "--ack"]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.Trim().ShouldBe(Superuser);
        f.Server.Requests.Select(static r => r.Method + " " + r.Path).ShouldBe(["GET /api/v3/core/users/me/"]);
        File.Exists(f.PathOf("links.txt")).ShouldBeFalse();
    }

    [Fact]
    public async Task A_delegated_command_signed_in_as_the_wrong_account_is_refused()
    {
        // Arrange
        using var f = AuthentikPeopleFixture.Converged();
        f.Server.ReportedUsername = "someone-else";

        // Act
        var result = await f.Run("links", extra: ["--person", "alice", "--links-file", f.PathOf("links.txt")]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.Trim().ShouldBe(Mismatch.Replace("'operator-example'", "'helper'", StringComparison.Ordinal));
        f.Server.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_delegated_command_runs_with_the_non_superuser_delegate()
    {
        // Arrange
        using var f = AuthentikPeopleFixture.Converged();

        // Act
        var result = await f.Run("links", extra: ["--person", "alice", "--links-file", f.PathOf("links.txt")]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        f.Server.Requests.All(static r => r.Authorization == "Bearer " + FakePeopleAuthentik.DelegateToken).ShouldBeTrue();
    }

    [Fact]
    public async Task An_operator_command_runs_with_the_superuser_operator()
    {
        // Arrange
        using var f = AuthentikPeopleFixture.Converged();

        // Act
        var result = await f.Run("plan");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        f.Server.Requests.All(static r => r.Authorization == "Bearer " + FakePeopleAuthentik.Token).ShouldBeTrue();
    }

    [Fact]
    public async Task A_delegated_command_without_a_declared_delegate_is_refused_before_any_request()
    {
        // Arrange
        using var f = new AuthentikPeopleFixture();
        var declaration = AuthentikPeopleFixture.Declaration.Replace("delegate:\n  account: helper\n  tokenRef: AK_DELEGATE_REF\n", string.Empty, StringComparison.Ordinal);

        // Act
        var result = await f.Run("links", declaration, ["--person", "alice", "--links-file", f.PathOf("links.txt")]);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("has no delegate section", StringComparison.Ordinal);
        f.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_delegate_that_names_the_operator_account_is_a_declaration_error()
    {
        // Arrange
        using var f = new AuthentikPeopleFixture();

        // Act
        var result = await f.Run("plan", AuthentikPeopleFixture.Declaration.Replace("account: helper", "account: operator-example", StringComparison.Ordinal));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("delegate must name a different account than operator", StringComparison.Ordinal);
        f.Server.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("verify", "audit")]
    [InlineData("export", "audit")]
    [InlineData("plan", "blueprints")]
    [InlineData("verify", "blueprints")]
    [InlineData("apply", "blueprints")]
    public async Task Audit_and_blueprint_commands_refuse_an_account_that_is_not_a_superuser(string verb, string group)
    {
        // Arrange
        using var f = new AuthentikFixture();
        f.Server.ReportedSuperuser = false;

        // Act
        var result = await f.Run(group, verb, extra: verb == "export" ? ["--output", f.PathOf("export.json")] : null);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldRefuseCaller(NotSuperuser);
        f.Server.Requests.Select(static r => r.Method + " " + r.Path).ShouldBe(["GET /api/v3/core/users/me/"]);
    }

    [Fact]
    public async Task Audit_refuses_a_token_that_belongs_to_another_account()
    {
        // Arrange
        using var f = new AuthentikFixture();
        f.Server.ReportedUsername = "someone-else";

        // Act
        var result = await f.Run("audit", "verify");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldRefuseCaller(Mismatch);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"user":{"username":"operator-example"}}""")]
    [InlineData("""{"user":{"username":7,"is_superuser":true}}""")]
    [InlineData("""{"user":{"username":"operator-example","is_superuser":"yes"}}""")]
    public async Task An_unreadable_account_report_is_not_confirmed_and_exits_two(string body)
    {
        // Arrange
        using var f = new AuthentikFixture();
        f.Server.MeBody = body;

        // Act
        var result = await f.Run("audit", "verify");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("did not confirm", StringComparison.Ordinal);
    }
}
