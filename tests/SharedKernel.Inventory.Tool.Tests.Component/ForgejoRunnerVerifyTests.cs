namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that verify compares labels exactly, reports offline without failing, and finds missing, duplicate and invisible runners.</summary>
public sealed class ForgejoRunnerVerifyTests
{
    /// <summary>A runners section with one organization registration.</summary>
    internal const string OrganizationOnly = """

        runners:
          registrations:
            - owner: acme
              name: ci
              labels:
                - docker
              serves:
                - acme/widgets
        """;

    [Fact]
    public async Task A_runner_with_the_declared_labels_that_the_repository_sees_passes_and_nothing_is_written()
    {
        // Arrange
        using var f = new ForgejoFixture();
        ForgejoRunnerSteps.ServeDeclared(f);
        f.Forge.Runners.AddRunner("user:dave", "personal", "idle", "docker");
        f.Forge.Runners.Repositories["dave/notes"] = true;

        // Act
        var result = await ForgejoRunnerSteps.Verify(f);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("OK acme/ci: status idle, labels [docker], version v9.9.9, visible to 1 declared repositories", StringComparison.Ordinal);
        result.Output.ShouldContain("OK dave/personal:", StringComparison.Ordinal);
        f.Forge.Writes.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("docker,extra", "missing [], extra [extra]")]
    [InlineData("", "missing [docker], extra []")]
    [InlineData("other", "missing [docker], extra [other]")]
    public async Task A_label_set_that_differs_either_way_fails_naming_the_difference(string labels, string expected)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(labels);
        using var f = new ForgejoFixture();
        f.Forge.Runners.AddRunner("org:acme", "ci", "idle", labels.Length == 0 ? [] : labels.Split(','));

        // Act
        var result = await ForgejoRunnerSteps.Verify(f, ForgejoDeclarations.WithRunners(OrganizationOnly));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1, result.Output);
        result.Output.ShouldContain("FAIL acme/ci: offers labels", StringComparison.Ordinal);
        result.Output.ShouldContain(expected, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_offline_runner_is_reported_and_does_not_fail_the_check()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.Runners.AddRunner("org:acme", "ci", "offline", "docker");

        // Act
        var result = await ForgejoRunnerSteps.Verify(f, ForgejoDeclarations.WithRunners(OrganizationOnly));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("NOTE ci: the forge reports 'offline'", StringComparison.Ordinal);
        result.Output.ShouldContain("OK acme/ci: status offline", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_missing_runner_fails_and_lists_the_names_registered_there()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.Runners.AddRunner("org:acme", "other", "idle", "docker");

        // Act
        var result = await ForgejoRunnerSteps.Verify(f, ForgejoDeclarations.WithRunners(OrganizationOnly));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1, result.Output);
        result.Output.ShouldContain("FAIL acme/ci: no runner with that name is registered. Registered there: other.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Two_rows_with_the_declared_name_are_ambiguous_and_fail()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.Runners.AddRunner("org:acme", "ci", "idle", "docker");
        f.Forge.Runners.AddRunner("org:acme", "ci", "idle", "docker");

        // Act
        var result = await ForgejoRunnerSteps.Verify(f, ForgejoDeclarations.WithRunners(OrganizationOnly));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1, result.Output);
        result.Output.ShouldContain("2 runners carry that name", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_served_repository_that_does_not_see_the_runner_fails()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.Runners.AddRunner("org:acme", "ci", "idle", "docker");
        var declaration = ForgejoDeclarations.WithRunners(OrganizationOnly.Replace("- acme/widgets", "- acme/widgets\n        - dave/notes", StringComparison.Ordinal));
        f.Forge.Runners.Repositories["dave/notes"] = true;

        // Act
        var result = await ForgejoRunnerSteps.Verify(f, declaration);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1, result.Output);
        result.Output.ShouldContain("FAIL acme/ci: dave/notes sees no runner called ci (visible there: nothing)", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_repository_with_actions_that_no_registration_serves_fails()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.Runners.AddRunner("org:acme", "ci", "idle", "docker");
        f.Forge.Runners.Repositories["acme/extra"] = true;

        // Act
        var result = await ForgejoRunnerSteps.Verify(f, ForgejoDeclarations.WithRunners(OrganizationOnly));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1, result.Output);
        result.Output.ShouldContain("FAIL acme/extra has Actions enabled and is not under serves", StringComparison.Ordinal);
        result.Output.ShouldNotContain("acme/scratch", StringComparison.Ordinal);
        result.Output.ShouldNotContain("FAIL acme/widgets", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_search_that_ignores_the_page_number_still_ends()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.Runners.AddRunner("org:acme", "ci", "idle", "docker");
        f.Forge.Runners.IgnorePage = true;

        // Act
        var result = await ForgejoRunnerSteps.Verify(f, ForgejoDeclarations.WithRunners(OrganizationOnly));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
    }

    [Theory]
    [InlineData("labels", "lists no labels to compare")]
    [InlineData("serves", "lists none")]
    public async Task A_registration_that_cannot_be_compared_fails_instead_of_passing(string missing, string reason)
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.Runners.AddRunner("org:acme", "ci", "idle", "docker");
        var declaration = missing == "labels"
            ? OrganizationOnly.Replace("      labels:\n        - docker\n", string.Empty, StringComparison.Ordinal)
            : ForgejoDeclarations.Runners.Replace("      serves:\n        - dave/notes", string.Empty, StringComparison.Ordinal);

        // Act
        var result = await ForgejoRunnerSteps.Verify(f, ForgejoDeclarations.WithRunners(declaration));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1, result.Output);
        result.Output.ShouldContain(reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("[1]")]
    [InlineData("\"docker\"")]
    public async Task Labels_in_an_unexpected_shape_fail_the_run(string labels)
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.Runners.AddRunner("org:acme", "ci", "idle", "docker");
        f.Forge.Runners.Labels = System.Text.Json.Nodes.JsonNode.Parse(labels);

        // Act
        var result = await ForgejoRunnerSteps.Verify(f, ForgejoDeclarations.WithRunners(OrganizationOnly));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveConfirmed();
    }

    [Fact]
    public async Task A_wrong_credential_fails_and_a_declaration_without_runners_is_refused()
    {
        // Arrange
        using var f = new ForgejoFixture();

        var wrong = await ForgejoRunnerSteps.Verify(f, token: "wrong-token");
        wrong.ShouldNotLeakSecrets();

        // Act
        var none = await ForgejoRunnerSteps.Verify(f, ForgejoFixture.Declaration);

        // Assert
        none.ShouldNotLeakSecrets();
        wrong.ExitCode.ShouldBe(2);
        none.ExitCode.ShouldBe(2);
        none.Output.ShouldContain("has no runners section", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("registrations: []", "registrations")]
    [InlineData("registrations:\n    - owner: acme\n      name: ci\n    - owner: ACME\n      name: ci", "twice")]
    [InlineData("registrations:\n    - owner: acme\n      name: ci\n      kind: team", "kind")]
    [InlineData("registrations:\n    - owner: acme\n      name: ci\n      labels: [docker, docker]", "twice")]
    [InlineData("registrations:\n    - owner: acme\n      name: ci\n      serves: [acme/widgets, ACME/widgets]", "twice")]
    [InlineData("registrations:\n    - owner: acme\n      name: ci\n      unknown: 1", "Invalid")]
    [InlineData("refuseOnHosts: [a, a]\n  registrations:\n    - owner: acme\n      name: ci", "twice")]
    public async Task An_invalid_runners_section_is_rejected_before_the_token_is_read(string section, string reason)
    {
        // Arrange
        using var f = new ForgejoFixture();

        // Act
        var result = await ForgejoRunnerSteps.Verify(f, ForgejoDeclarations.WithRunners("\nrunners:\n  " + section));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain(reason, StringComparison.Ordinal);
        f.SecretReads.ShouldBe(0);
        f.Transports.ShouldBe(0);
    }
}
