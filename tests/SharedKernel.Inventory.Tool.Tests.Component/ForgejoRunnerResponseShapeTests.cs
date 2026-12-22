namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that answers in an unexpected shape fail a runner command by name instead of being read as success or idle.</summary>
public sealed class ForgejoRunnerResponseShapeTests
{
    [Theory]
    [InlineData("[]")]
    [InlineData("{\"id\":1,\"uuid\":\"u\"}")]
    [InlineData("{\"id\":1,\"token\":\"t\"}")]
    public async Task A_registration_answer_without_a_uuid_and_token_is_a_failure_and_no_file_is_written(string answer)
    {
        // Arrange
        using var f = new ForgejoFixture();
        using var dir = new TemporaryDirectory();
        f.Forge.Runners.RegisterAnswer = answer;

        // Act
        var result = await ForgejoRunnerSteps.Mint(f, "acme", "ci", Path.Join(dir.Path, "token"));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1, result.Output);
        result.Output.ShouldContain("returned no uuid and token", StringComparison.Ordinal);
        File.Exists(Path.Join(dir.Path, "token")).ShouldBeFalse();
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("{\"sha1\":\"temporary-user-token-x\"}")]
    [InlineData("{\"id\":0,\"sha1\":\"temporary-user-token-x\"}")]
    [InlineData("{\"id\":5}")]
    public async Task A_temporary_token_answer_that_cannot_be_used_stops_a_user_mint(string answer)
    {
        // Arrange
        using var f = new ForgejoFixture();
        using var dir = new TemporaryDirectory();
        f.Forge.Runners.TokenAnswer = answer;

        // Act
        var result = await ForgejoRunnerSteps.Mint(f, "dave", "personal", Path.Join(dir.Path, "token"));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2, result.Output);
        f.Forge.Runners.Named("user:dave", "personal").ShouldBeEmpty();
    }

    [Fact]
    public async Task An_earlier_row_without_a_numeric_identifier_stops_the_mint_before_a_new_one_is_created()
    {
        // Arrange
        using var f = new ForgejoFixture();
        using var dir = new TemporaryDirectory();
        f.Forge.Replace("orgs/acme/actions/runners", "[{\"name\":\"ci\",\"id\":\"one\"}]");

        // Act
        var result = await ForgejoRunnerSteps.Mint(f, "acme", "ci", Path.Join(dir.Path, "token"));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2, result.Output);
        f.Forge.Writes.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("{\"ok\":true}")]
    [InlineData("{\"data\":{}}")]
    [InlineData("{\"data\":[1]}")]
    [InlineData("{\"data\":[{\"has_actions\":true}]}")]
    public async Task A_repository_search_in_an_unexpected_shape_fails_verification(string answer)
    {
        // Arrange
        using var f = new ForgejoFixture();
        ForgejoRunnerSteps.ServeDeclared(f);
        f.Forge.Replace("repos/search", answer);

        // Act
        var result = await ForgejoRunnerSteps.Verify(f, ForgejoDeclarations.WithRunners(ForgejoRunnerVerifyTests.OrganizationOnly));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveConfirmed();
    }

    [Fact]
    public async Task A_search_that_never_ends_fails_instead_of_concluding_from_a_partial_list()
    {
        // Arrange
        using var f = new ForgejoFixture();
        ForgejoRunnerSteps.ServeDeclared(f);
        f.Forge.Runners.Endless = true;

        // Act
        var result = await ForgejoRunnerSteps.Verify(f, ForgejoDeclarations.WithRunners(ForgejoRunnerVerifyTests.OrganizationOnly));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveConfirmed();
    }

    [Fact]
    public async Task A_runner_without_status_version_or_labels_is_reported_as_unknown_and_fails_on_its_labels()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.Replace("orgs/acme/actions/runners", "[{\"name\":\"ci\",\"labels\":null}]");
        f.Forge.Replace("repos/acme/widgets/actions/runners", "[{\"name\":\"ci\"}]");

        // Act
        var result = await ForgejoRunnerSteps.Verify(f, ForgejoDeclarations.WithRunners(ForgejoRunnerVerifyTests.OrganizationOnly));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1, result.Output);
        result.Output.ShouldContain("offers labels [], the declaration has [docker]", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_runner_without_a_reported_status_or_version_passes_when_its_labels_match()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.Replace("orgs/acme/actions/runners", "[{\"name\":\"ci\",\"labels\":[\"docker\"]}]");
        f.Forge.Replace("repos/acme/widgets/actions/runners", "[{\"name\":\"ci\"}]");

        // Act
        var result = await ForgejoRunnerSteps.Verify(f, ForgejoDeclarations.WithRunners(ForgejoRunnerVerifyTests.OrganizationOnly));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("status unknown, labels [docker], version unknown", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_job_with_missing_fields_is_still_counted_and_printed_with_question_marks()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.Replace("admin/actions/runners/jobs", "[{\"status\":\"waiting\",\"run_id\":\"r1\"}]");

        // Act
        var result = await ForgejoRunnerSteps.Queue(f, refuse: true);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("  waiting ? (run r1, repo_id ?)", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_a_host_name_override_the_real_machine_name_is_used_and_does_not_match_a_declared_host()
    {
        // Arrange
        using var f = new ForgejoFixture();
        using var dir = new TemporaryDirectory();
        f.HostName = null;

        // Act
        var result = await ForgejoRunnerSteps.Mint(f, "acme", "ci", Path.Join(dir.Path, "token"));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
    }
}
