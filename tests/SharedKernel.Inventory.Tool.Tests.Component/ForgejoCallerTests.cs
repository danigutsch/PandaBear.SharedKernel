namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that every Forgejo API command checks who the token belongs to and refuses a mismatching or wrongly privileged account before any other request.</summary>
public sealed class ForgejoCallerTests
{
    private const string NotAdmin = "Refused: Forgejo account 'operator-example' is not a site administrator, but this command uses the /admin routes or needs a listing of every repository. Nothing was changed.";
    private const string Admin = "Refused: Forgejo account 'delegate-example' is a site administrator, but this command needs only repository or organization owner rights. Use a non-administrator account. Nothing was changed.";

    private static readonly string[] UserOnly = ["GET /api/v1/user"];

    [Theory]
    [InlineData("protection", "plan")]
    [InlineData("protection", "apply")]
    [InlineData("protection", "verify")]
    [InlineData("access", "plan")]
    [InlineData("access", "apply")]
    [InlineData("access", "verify")]
    public async Task Site_wide_commands_refuse_an_account_that_is_not_a_site_administrator_before_any_other_request(string group, string verb)
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.ReportedAdmin = false;

        // Act
        var result = await f.Run(group, verb);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.Trim().ShouldBe(NotAdmin);
        f.Forge.Requests.Select(static r => r.Method + " " + r.Path).ShouldBe(UserOnly);
    }

    [Theory]
    [InlineData("protection", "plan")]
    [InlineData("access", "apply")]
    public async Task A_token_of_another_account_is_refused_before_any_other_request(string group, string verb)
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.ReportedLogin = "someone-else";

        // Act
        var result = await f.Run(group, verb);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.Trim().ShouldBe("Refused: the Forgejo token belongs to account 'someone-else', but the declaration names 'operator-example'. Nothing was changed.");
        f.Forge.Requests.Select(static r => r.Method + " " + r.Path).ShouldBe(UserOnly);
    }

    [Fact]
    public async Task The_login_comparison_ignores_case_because_forgejo_logins_are_case_insensitive()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.ReportedLogin = "Operator-Example";

        // Act
        var result = await f.Run("protection", "plan");

        // Assert
        result.ExitCode.ShouldBe(0, result.Output);
    }

    [Fact]
    public async Task The_override_audit_refuses_a_site_administrator_before_any_other_request()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.ReportedAdmin = true;

        // Act
        var result = await f.Run("protection", "audit");

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.Trim().ShouldBe(Admin);
        f.Forge.Requests.Select(static r => r.Method + " " + r.Path).ShouldBe(UserOnly);
    }

    [Fact]
    public async Task An_organization_runner_mint_refuses_a_site_administrator_without_a_write()
    {
        // Arrange
        using var f = new ForgejoFixture();
        using var dir = new TemporaryDirectory();
        f.Forge.ReportedAdmin = true;

        // Act
        var result = await ForgejoRunnerSteps.Mint(f, "acme", "ci", Path.Join(dir.Path, "token"));

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.Trim().ShouldBe(Admin);
        f.Forge.Requests.Select(static r => r.Method + " " + r.Path).ShouldBe(UserOnly);
        File.Exists(Path.Join(dir.Path, "token")).ShouldBeFalse();
    }

    [Fact]
    public async Task An_organization_runner_mint_runs_with_the_delegate_token()
    {
        // Arrange
        using var f = new ForgejoFixture();
        using var dir = new TemporaryDirectory();

        // Act
        var result = await ForgejoRunnerSteps.Mint(f, "acme", "ci", Path.Join(dir.Path, "token"));

        // Assert
        result.ExitCode.ShouldBe(0, result.Output);
        f.Forge.Requests.Take(2).All(static r => r.Authorization == "token " + FakeForgejo.DelegateToken).ShouldBeTrue();
        f.Forge.Requests.Any(static r => r.Path.StartsWith("/api/v1/admin/", StringComparison.Ordinal)).ShouldBeFalse();
    }

    [Theory]
    [InlineData("mint")]
    [InlineData("queue")]
    [InlineData("verify")]
    public async Task User_runner_mint_queue_and_verify_refuse_an_account_that_is_not_a_site_administrator(string verb)
    {
        // Arrange
        using var f = new ForgejoFixture();
        using var dir = new TemporaryDirectory();
        f.Forge.ReportedAdmin = false;

        // Act
        var result = verb switch
        {
            "mint" => await ForgejoRunnerSteps.Mint(f, "dave", "personal", Path.Join(dir.Path, "token")),
            "queue" => await ForgejoRunnerSteps.Queue(f, refuse: false),
            _ => await ForgejoRunnerSteps.Verify(f, ForgejoDeclarations.WithRunners())
        };

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.Trim().ShouldBe(NotAdmin);
        f.Forge.Requests.Select(static r => r.Method + " " + r.Path).ShouldBe(UserOnly);
    }

    [Theory]
    [InlineData("nobody", "ci")]
    [InlineData("acme", "other")]
    public async Task A_mint_for_an_undeclared_registration_signs_in_as_the_operator_and_is_refused_for_that_reason(string owner, string name)
    {
        // Arrange
        using var f = new ForgejoFixture();
        using var dir = new TemporaryDirectory();

        // Act
        var result = await ForgejoRunnerSteps.Mint(f, owner, name, Path.Join(dir.Path, "token"));

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("The declaration has no registration with that owner and name.", StringComparison.Ordinal);
        f.Forge.Requests.Select(static r => r.Method + " " + r.Path).ShouldBe(UserOnly);
        f.Forge.Requests[0].Authorization.ShouldBe("token " + FakeForgejo.Token);
    }

    [Fact]
    public async Task A_delegated_command_without_a_declared_delegate_is_refused_before_any_request()
    {
        // Arrange
        using var f = new ForgejoFixture();
        var declaration = ForgejoFixture.Declaration.Replace("delegate:\n  account: delegate-example\n  tokenRef: FORGE_DELEGATE_REF\n", string.Empty, StringComparison.Ordinal);

        // Act
        var result = await f.Run("protection", "audit", declaration);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("has no delegate section", StringComparison.Ordinal);
        f.Forge.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_delegate_that_names_the_operator_account_is_a_declaration_error()
    {
        // Arrange
        using var f = new ForgejoFixture();

        // Act
        var result = await f.Run("protection", "plan", ForgejoFixture.Declaration.Replace("account: delegate-example", "account: Operator-Example", StringComparison.Ordinal));

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("delegate must name a different account than operator", StringComparison.Ordinal);
        f.Forge.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"login":"operator-example"}""")]
    [InlineData("""{"login":7,"is_admin":true}""")]
    [InlineData("""{"login":"operator-example","is_admin":"yes"}""")]
    [InlineData("[]")]
    public async Task An_unreadable_account_report_is_not_confirmed_and_exits_two(string body)
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.UserBody = body;

        // Act
        var result = await f.Run("protection", "plan");

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("did not confirm", StringComparison.Ordinal);
    }
}
