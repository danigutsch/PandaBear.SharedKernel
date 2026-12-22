namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that the posture report ranks its findings, exits by them, and never prints a recovery code.</summary>
public sealed class AuthentikPeoplePostureTests
{
    [Fact]
    public async Task A_weak_administrator_and_spent_codes_are_findings_ranked_worst_first_and_exit_one()
    {
        // Arrange
        using var f = AuthentikPeopleFixture.Converged();
        f.Server.AddDevice("static", "bob", "paper-codes", codes: []);
        f.Server.AddDevice("static", "alice", "paper-codes", codes: [FakePeopleAuthentik.Code + "\n" + FakePeopleAuthentik.Code + "-2"]);

        // Act
        var result = await f.Run("posture");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1, result.Output);
        var lines = result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        lines.Select(static line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries)[1]).Skip(1).Take(3).ToArray().ShouldBe(["no_second_factor", "recovery_codes_exhausted", "recovery_codes_uncounted"]);
        result.Output.ShouldContain("alice is in admins with no confirmed second factor -> enroll one", StringComparison.Ordinal);
        result.Output.ShouldContain("bob has no paper code left", StringComparison.Ordinal);
        result.Output.ShouldContain("alice has 2 paper code(s) left", StringComparison.Ordinal);
        result.Output.ShouldContain("3 finding(s), worst first", StringComparison.Ordinal);
        f.Server.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_healthy_site_has_no_findings_and_exits_zero()
    {
        // Arrange
        using var f = AuthentikPeopleFixture.Converged();
        f.Server.AddDevice("webauthn", "alice");
        f.Server.AddDevice("static", "alice", codes: ["a\nb\nc", "d"]);

        // Act
        var result = await f.Run("posture");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("0 findings across 1 administrator(s) and 1 paper-code set(s)", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_an_admin_group_only_the_paper_codes_are_checked()
    {
        // Arrange
        using var f = AuthentikPeopleFixture.Converged();
        f.Server.FlatStaticOwner = true;
        f.Server.AddDevice("static", "bob", codes: []);

        // Act
        var result = await f.Run("posture", AuthentikPeopleFixture.Declaration.Replace("  adminGroup: admins\n", string.Empty, StringComparison.Ordinal));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("administrator second factors are not checked", StringComparison.Ordinal);
        result.Output.ShouldContain("bob has no paper code left", StringComparison.Ordinal);
        f.Server.Requests.ShouldNotContain(static r => r.Path.Contains("/totp/", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_paper_code_set_whose_owner_is_unknown_is_still_counted()
    {
        // Arrange
        using var f = AuthentikPeopleFixture.Converged();
        f.Server.FlatStaticOwner = true;
        f.Server.AddDevice("totp", "alice");
        f.Server.AddDevice("static", "root", codes: []);
        f.Server.ForgetUser("root");

        // Act
        var result = await f.Run("posture");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("? has no paper code left", StringComparison.Ordinal);
    }
}
