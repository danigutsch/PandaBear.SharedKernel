using static SharedKernel.Inventory.Tool.Tests.Component.ForgejoRunnerVerifyTests;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Pins the exact verdict lines of the runner check: what is printed for a passing registration, for each way a registration fails, and for repositories no registration serves.</summary>
public sealed class ForgejoRunnerVerifyOutputTests
{
    private const string Undeclared = " has Actions enabled and is not under serves of any registration. Its jobs compete for the same runner slots and appear in no declared queue. Declare it, or turn its Actions off.";

    [Fact]
    public async Task A_correct_registration_prints_one_line_and_nothing_else()
    {
        // Arrange
        using var f = new ForgejoFixture();
        ForgejoRunnerSteps.ServeDeclared(f);

        // Act
        var result = await ForgejoRunnerSteps.Verify(f, ForgejoDeclarations.WithRunners(OrganizationOnly));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldBe("OK acme/ci: status idle, labels [docker], version v9.9.9, visible to 1 declared repositories\n");
    }

    [Fact]
    public async Task The_labels_of_a_registration_are_listed_sorted_in_the_ok_line()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.Runners.AddRunner("org:acme", "ci", "idle", "zeta", "docker", "alpha");
        var declaration = OrganizationOnly.Replace("- docker", "- zeta\n        - docker\n        - alpha", StringComparison.Ordinal);

        // Act
        var result = await ForgejoRunnerSteps.Verify(f, ForgejoDeclarations.WithRunners(declaration));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldBe("OK acme/ci: status idle, labels [alpha, docker, zeta], version v9.9.9, visible to 1 declared repositories\n");
    }

    [Fact]
    public async Task A_label_difference_is_printed_with_both_sets_sorted_and_the_missing_and_extra_labels_sorted()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.Runners.AddRunner("org:acme", "ci", "idle", "zeta", "docker", "alpha", "alpha");
        var declaration = OrganizationOnly.Replace("- docker", "- gamma\n        - docker\n        - beta", StringComparison.Ordinal);

        // Act
        var result = await ForgejoRunnerSteps.Verify(f, ForgejoDeclarations.WithRunners(declaration));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1, result.Output);
        result.Output.ShouldBe("FAIL acme/ci: offers labels [alpha, docker, zeta], the declaration has [beta, docker, gamma]; missing [beta, gamma], extra [alpha, zeta]. A missing label queues jobs forever; an extra one means the runner accepts work nobody reviewed.\n");
    }

    [Fact]
    public async Task Only_a_missing_label_or_only_an_extra_label_is_enough_to_fail()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.Runners.AddRunner("org:acme", "ci", "idle", "docker", "extra");
        using var g = new ForgejoFixture();
        g.Forge.Runners.AddRunner("org:acme", "ci", "idle", "docker");
        var declaration = OrganizationOnly.Replace("- docker", "- docker\n        - wanted", StringComparison.Ordinal);

        var extra = await ForgejoRunnerSteps.Verify(f, ForgejoDeclarations.WithRunners(OrganizationOnly));
        extra.ShouldNotLeakSecrets();

        // Act
        var missing = await ForgejoRunnerSteps.Verify(g, ForgejoDeclarations.WithRunners(declaration));

        // Assert
        missing.ShouldNotLeakSecrets();
        extra.Output.ShouldContain("; missing [], extra [extra].", StringComparison.Ordinal);
        missing.Output.ShouldContain("; missing [wanted], extra [].", StringComparison.Ordinal);
        extra.ExitCode.ShouldBe(1);
        missing.ExitCode.ShouldBe(1);
    }

    [Fact]
    public async Task A_missing_runner_lists_the_registered_names_sorted()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.Runners.AddRunner("org:acme", "zz");
        f.Forge.Runners.AddRunner("org:acme", "aa");
        f.Forge.Runners.AddRunner("org:acme", "mm");

        // Act
        var result = await ForgejoRunnerSteps.Verify(f, ForgejoDeclarations.WithRunners(OrganizationOnly));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1, result.Output);
        result.Output.ShouldContain("FAIL acme/ci: no runner with that name is registered. Registered there: aa, mm, zz. Until one is, every job queues rather than fails.\n", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_repository_that_sees_other_runners_lists_their_names_sorted()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.Runners.AddRunner("org:acme", "ci", "idle", "docker");
        f.Forge.Runners.AddRunner("org:dave", "zz");
        f.Forge.Runners.AddRunner("org:dave", "aa");
        f.Forge.Runners.Repositories["dave/notes"] = true;
        var declaration = OrganizationOnly.Replace("- acme/widgets", "- acme/widgets\n        - dave/notes", StringComparison.Ordinal);

        // Act
        var result = await ForgejoRunnerSteps.Verify(f, ForgejoDeclarations.WithRunners(declaration));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1, result.Output);
        result.Output.ShouldBe("FAIL acme/ci: dave/notes sees no runner called ci (visible there: aa, zz). Each owner needs its own registration; an organization runner does not serve a user-owned repository, and its jobs would queue until they are cancelled.\n");
    }

    [Fact]
    public async Task A_passing_registration_goes_to_standard_output_and_an_undeclared_repository_to_standard_error()
    {
        // Arrange
        using var f = new ForgejoFixture();
        ForgejoRunnerSteps.ServeDeclared(f);
        f.Forge.Runners.Repositories["beta/x"] = true;

        // Act
        var result = await f.RunStreams("runners", "verify", ForgejoDeclarations.WithRunners(OrganizationOnly));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1, result.Error);
        result.Output.ShouldBe("OK acme/ci: status idle, labels [docker], version v9.9.9, visible to 1 declared repositories\n");
        result.Error.ShouldBe("FAIL beta/x" + Undeclared + "\n");
    }

    [Fact]
    public async Task A_failing_registration_goes_to_standard_error_and_its_status_note_stays_on_standard_output()
    {
        // Arrange
        using var f = new ForgejoFixture();
        f.Forge.Runners.AddRunner("org:acme", "ci", "offline", "docker", "extra");

        // Act
        var result = await f.RunStreams("runners", "verify", ForgejoDeclarations.WithRunners(OrganizationOnly));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1, result.Error);
        result.Output.ShouldStartWith("NOTE ci: the forge reports 'offline'.", StringComparison.Ordinal);
        result.Output.ShouldNotContain("FAIL", StringComparison.Ordinal);
        result.Error.ShouldStartWith("FAIL acme/ci: offers labels [docker, extra]", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Two_failing_registrations_fail_the_run()
    {
        // Arrange
        using var f = new ForgejoFixture();

        // Act
        var result = await ForgejoRunnerSteps.Verify(f);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1, result.Output);
        result.Output.ShouldContain("FAIL acme/ci:", StringComparison.Ordinal);
        result.Output.ShouldContain("FAIL dave/personal:", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Repositories_without_a_registration_are_listed_sorted_without_regard_to_case_and_declared_ones_are_matched_without_regard_to_case()
    {
        // Arrange
        using var f = new ForgejoFixture();
        ForgejoRunnerSteps.ServeDeclared(f);
        f.Forge.Runners.Repositories["ACME/Widgets"] = true;
        f.Forge.Runners.Repositories["beta/x"] = true;
        f.Forge.Runners.Repositories["Alpha/y"] = true;
        f.Forge.Runners.Repositories["gamma/z"] = true;
        f.Forge.Runners.Repositories["delta/off"] = false;

        // Act
        var result = await ForgejoRunnerSteps.Verify(f, ForgejoDeclarations.WithRunners(OrganizationOnly));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1, result.Output);
        result.Output.ShouldBe("OK acme/ci: status idle, labels [docker], version v9.9.9, visible to 1 declared repositories\nFAIL Alpha/y, beta/x, gamma/z" + Undeclared + "\n");
    }
}
