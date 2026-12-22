using System.Net;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves the one-way startup wizard: what is pending, what is refused, how an interrupted run resumes and that nothing is completed for a stranger.</summary>
public sealed class JellyfinWizardTests
{
    private static readonly string[] WizardPaths = ["/Startup/User", "/Startup/Configuration", "/Startup/RemoteAccess", "/Startup/Complete"];

    [Fact]
    public async Task Plan_on_a_fresh_server_names_the_pending_work_and_writes_nothing()
    {
        // Arrange
        using var f = new JellyfinFixture();

        // Act
        var result = await f.Run("plan");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("PENDING startup wizard: never completed", StringComparison.Ordinal);
        result.Output.ShouldContain("administrator keeper", StringComparison.Ordinal);
        result.Output.ShouldContain("network, encoding, accounts, libraries", StringComparison.Ordinal);
        f.Server.Requests.Select(static request => request.Path).ShouldBe(["/Startup/User"]);
        f.Server.Completed.ShouldBeFalse();
    }

    [Fact]
    public async Task Plan_of_a_declaration_with_no_other_section_names_only_the_wizard()
    {
        // Arrange
        using var f = new JellyfinFixture();

        // Act
        var data = JellyfinFixture.Declaration[..JellyfinFixture.Declaration.IndexOf("network:", StringComparison.Ordinal)];

        // Assert
        var planned = await f.Run("plan", data);
        planned.ShouldNotLeakSecrets();
        planned.ShouldNotHaveWrittenUnlessApplying();
        planned.Output.ShouldContain("then nothing else are compared", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Verify_on_a_fresh_server_fails()
    {
        // Arrange
        using var f = new JellyfinFixture();

        // Act
        var result = await f.Run("verify");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("DRIFT startup wizard: never completed", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Apply_posts_every_step_in_order_including_the_one_without_a_body_and_converges_everything()
    {
        // Arrange
        using var f = new JellyfinFixture();

        // Act
        var result = await f.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("CONVERGED startup wizard and administrator keeper", StringComparison.Ordinal);
        result.Output.ShouldContain("Jellyfin verified.", StringComparison.Ordinal);
        var steps = f.Server.Writes.Where(static request => request.Path.StartsWith("/Startup/", StringComparison.Ordinal)).ToArray();
        steps.Select(static step => step.Path).ShouldBe(WizardPaths);
        steps.Select(static step => step.Method).Distinct().ShouldBe(["POST"]);
        steps[3].Body.ShouldBeEmpty();
        f.Server.WizardConfiguration!["ServerName"]!.GetValue<string>().ShouldBe("fixture-lab");
        f.Server.Completed.ShouldBeTrue();
        f.Server.Users.Select(static user => user.Name).ShouldBe(["keeper", "alice", "bob"]);
        f.Server.Libraries.ShouldHaveSingleItem()["Name"]!.GetValue<string>().ShouldBe("Films");
    }

    [Fact]
    public async Task After_apply_the_next_plan_is_empty_and_verify_passes()
    {
        // Arrange
        using var f = new JellyfinFixture();

        // Act, Assert
        var applied = await f.Run("apply");
        applied.ShouldNotLeakSecrets();
        applied.ShouldNotHaveWrittenUnlessApplying();
        applied.ExitCode.ShouldBe(0);
        f.Server.Requests.Clear();
        var plan = await f.Run("plan");
        plan.ShouldNotLeakSecrets();
        plan.ShouldNotHaveWrittenUnlessApplying();
        plan.ExitCode.ShouldBe(0);
        plan.Output.ReplaceLineEndings("\n").ShouldBe("No changes.\n");
        var verify = await f.Run("verify");
        verify.ShouldNotLeakSecrets();
        verify.ShouldNotHaveWrittenUnlessApplying();
        verify.ExitCode.ShouldBe(0);
        verify.Output.ShouldContain("OK Jellyfin matches the declaration.", StringComparison.Ordinal);
        f.Server.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_run_interrupted_after_the_user_step_resumes_without_a_second_user_step()
    {
        // Arrange
        using var f = new JellyfinFixture();
        f.Server.StartWizardAs("keeper", JellyfinFixture.AdminPassword);

        // Act
        var result = await f.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(0, result.Output);
        f.Server.Writes.Select(static request => request.Path).ShouldNotContain("/Startup/User");
        f.Server.Completed.ShouldBeTrue();
        f.Server.Users.Count(static user => user.Name == "keeper").ShouldBe(1);
    }

    [Theory]
    [InlineData("outsider", JellyfinFixture.AdminPassword)]
    [InlineData("keeper", "somebody-elses-password")]
    public async Task A_wizard_that_somebody_else_started_is_refused_and_never_completed(string name, string password)
    {
        // Arrange
        using var f = new JellyfinFixture();
        f.Server.StartWizardAs(name, password);

        // Act
        var result = await f.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("started by another administrator", StringComparison.Ordinal);
        f.Server.Completed.ShouldBeFalse();
        f.Server.Writes.Select(static request => request.Path).ShouldNotContain("/Startup/Complete");
    }

    [Fact]
    public async Task A_wizard_that_somebody_else_configured_is_refused_before_the_first_write()
    {
        // Arrange
        using var f = new JellyfinFixture();
        f.Server.WizardConfiguration = new JsonObject { ["ServerName"] = "theirs", ["UICulture"] = "fr-FR" };
        var before = f.Server.WizardConfiguration.ToJsonString();

        // Act
        var result = await f.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("started by another administrator", StringComparison.Ordinal);
        f.Server.Writes.Where(static request => request.Path != "/Users/AuthenticateByName").ShouldBeEmpty();
        f.Server.WizardConfiguration.ToJsonString().ShouldBe(before);
        f.Server.Users.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_wizard_started_by_somebody_else_with_a_user_is_refused_before_any_other_write()
    {
        // Arrange
        using var f = new JellyfinFixture();
        f.Server.StartWizardAs("outsider", "x");

        // Act, Assert
        var applied = await f.Run("apply");
        applied.ShouldNotLeakSecrets();
        applied.ShouldNotHaveWrittenUnlessApplying();
        applied.ExitCode.ShouldBe(2);
        f.Server.Writes.Select(static request => request.Path).ShouldBe(["/Startup/User"]);
        f.Server.WizardConfiguration.ShouldBeNull();
    }

    [Fact]
    public async Task A_failed_step_leaves_the_wizard_pending_and_the_retry_completes_it()
    {
        // Arrange
        using var f = new JellyfinFixture();
        f.Server.Fail = HttpStatusCode.InternalServerError;
        f.Server.FailPath = "/Startup/RemoteAccess";

        // Act
        var broken = await f.Run("apply");

        // Assert
        broken.ShouldNotLeakSecrets();
        broken.ShouldNotHaveWrittenUnlessApplying();
        broken.ExitCode.ShouldBe(2);
        broken.Output.ShouldContain("status 500", StringComparison.Ordinal);
        f.Server.Completed.ShouldBeFalse();
        f.Server.Fail = null;
        var retry = await f.Run("apply");
        retry.ShouldNotLeakSecrets();
        retry.ShouldNotHaveWrittenUnlessApplying();
        retry.ExitCode.ShouldBe(0, retry.Output);
        f.Server.Completed.ShouldBeTrue();
    }

    [Fact]
    public async Task A_server_that_was_set_up_by_somebody_else_is_refused_and_untouched()
    {
        // Arrange
        using var f = new JellyfinFixture();

        // Act
        f.Server.Finish("outsider", "outsider-secret-value");

        // Assert
        foreach (var verb in new[] { "plan", "apply", "verify" })
        {
            var result = await f.Run(verb);
            result.ShouldNotLeakSecrets();
            result.ShouldNotHaveWrittenUnlessApplying();
            result.ShouldReportRefusedAdministrator();
        }

        f.Server.Writes.ShouldBeEmpty();
        f.Server.Users.ShouldHaveSingleItem().Name.ShouldBe("outsider");
        f.Server.Network["KnownProxies"]!.AsArray().ShouldBeEmpty();
    }

    [Fact]
    public async Task A_server_that_is_still_starting_is_not_taken_for_a_finished_wizard()
    {
        // Arrange
        using var f = new JellyfinFixture();
        f.Server.Fail = HttpStatusCode.ServiceUnavailable;
        f.Server.FailPath = "/Startup/User";

        // Act
        var result = await f.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("status 503", StringComparison.Ordinal);
        f.Server.Requests.ShouldHaveSingleItem();
    }
}
