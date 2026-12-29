using System.Runtime.Versioning;
using static SharedKernel.Secrets.Tool.Tests.Component.SecretsToolHarness;

namespace SharedKernel.Secrets.Tool.Tests.Component;

/// <summary>Tests <c>identity check</c> with a fake age-keygen.</summary>
[Trait(TestTraitNames.CapabilityName, "Secrets")]
[UnsupportedOSPlatform("windows")]
public sealed class IdentityCheckCommandTests
{
    [UnixFact]
    public async Task A_private_file_in_a_private_directory_passes_without_a_program()
    {
        // Arrange
        using var scenario = IdentityScenario.WithIdentity();

        // Act
        var run = await scenario.Check();

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContain($"{scenario.FilePath}: private identity file", StringComparison.Ordinal);
        run.ShouldNotShowAKey();
        scenario.Runner.Requests.ShouldBeEmpty();
    }

    [UnixFact]
    public async Task A_missing_file_is_a_finding()
    {
        // Arrange
        using var scenario = IdentityScenario.Empty();

        // Act
        var run = await scenario.Check("--recipient", TestRecipients.First);

        // Assert
        run.ShouldHaveFinding("does not exist");
        scenario.Runner.Requests.ShouldBeEmpty();
    }

    [UnixFact]
    public async Task The_identity_of_a_given_recipient_is_recognised_and_travels_only_on_standard_input()
    {
        // Arrange
        using var scenario = IdentityScenario.WithIdentity();

        // Act
        var run = await scenario.Check("--recipient", TestRecipients.First);

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContain($"holds the identity of {TestRecipients.First}", StringComparison.Ordinal);
        run.ShouldNotShowAKey();
        var request = scenario.Runner.Requests.ShouldHaveSingleItem();
        request.Arguments.ShouldBe(["-y"]);
        request.Environment.ShouldBeEmpty();
    }

    [UnixFact]
    public async Task The_identity_of_another_recipient_is_a_finding()
    {
        // Arrange
        using var scenario = IdentityScenario.WithIdentity();

        // Act
        var run = await scenario.Check("--recipient", TestRecipients.Second);

        // Assert
        run.ShouldHaveFinding($"does not hold the identity of {TestRecipients.Second}");
    }

    [UnixFact]
    public async Task A_file_with_two_identities_holds_both_and_not_a_third()
    {
        // Arrange
        using var scenario = IdentityScenario.WithContent($"# laptop\r\n{FakeKeys.Secret}\r\n\r\n{FakeKeys.Varied}");

        // Act
        var both = await scenario.Check("--recipient", TestRecipients.First, "--recipient", TestRecipients.Second);
        var third = await scenario.Check("--recipient", TestRecipients.First, "--recipient", TestRecipients.Third);

        // Assert
        both.ShouldSucceed();
        third.ShouldHaveFinding($"does not hold the identity of {TestRecipients.Third}");
    }

    [UnixFact]
    public async Task A_second_identity_is_a_finding_only_with_the_option_for_a_single_one()
    {
        // Arrange
        using var scenario = IdentityScenario.WithContent($"{FakeKeys.Secret}\n{FakeKeys.Varied}\n");

        // Act
        var plain = await scenario.Check();
        var single = await scenario.Check("--single");

        // Assert
        plain.ShouldSucceed();
        single.ShouldHaveFinding("holds 2 different identities, but must hold exactly one");
        single.ShouldNotShowAKey();
    }

    [UnixFact]
    public async Task A_single_identity_passes_alone_and_with_its_recipient()
    {
        // Arrange
        using var scenario = IdentityScenario.WithIdentity();

        // Act
        var alone = await scenario.Check("--single");
        var own = await scenario.Check("--single", "--recipient", TestRecipients.First);
        var other = await scenario.Check("--single", "--recipient", TestRecipients.Second);

        // Assert
        alone.ShouldSucceed();
        own.ShouldSucceed();
        other.ShouldHaveFinding($"does not hold the identity of {TestRecipients.Second}");
    }

    [UnixTheory]
    [InlineData("AGE-PLUGIN-YUBIKEY-1QQQQQQQQQQQ\n", "not a native age identity")]
    [InlineData("AGE-SECRET-KEY-1TRUNCATED\n", "Could not derive")]
    public async Task Content_that_cannot_be_judged_is_no_verdict_and_not_shown(string content, string problem)
    {
        // Arrange
        using var scenario = IdentityScenario.WithContent(content);

        // Act
        var run = await scenario.Check("--recipient", TestRecipients.First);

        // Assert
        run.ShouldFail(2, problem);
        run.ShouldNotShowAKey();
        run.Error.ShouldNotContain("TRUNCATED", StringComparison.Ordinal);
    }

    [UnixFact]
    public async Task A_missing_program_a_missing_path_and_a_private_key_as_recipient_are_refused()
    {
        // Arrange
        using var scenario = IdentityScenario.WithIdentity();

        // Act
        var noProgram = await Run(scenario.Home, scenario.Runner, ResolveNone, null, null, "identity", "check", "--identity", scenario.FilePath, "--recipient", TestRecipients.First);
        var noPath = await scenario.Run(null, "identity", "check");
        var key = await scenario.Check("--recipient", FakeKeys.Secret);

        // Assert
        noProgram.ShouldFail(2, "was not found on PATH");
        noPath.ShouldFail(2, "No identity file");
        key.ShouldFail(2, "private age identity");
        key.ShouldNotShowAKey();
    }

    [UnixFact]
    public async Task A_key_in_place_of_the_path_is_refused_and_not_shown()
    {
        // Arrange
        using var scenario = IdentityScenario.Empty();
        Dictionary<string, string> variables = new() { ["SOPS_AGE_KEY_FILE"] = FakeKeys.Secret };

        // Act
        var run = await Run(scenario.Home, scenario.Runner, ResolveAll, null, variables, "identity", "check");

        // Assert
        run.ShouldFail(2, "never the key itself");
        run.ShouldNotShowAKey();
    }

    [UnixFact]
    public async Task The_path_comes_from_the_environment_when_no_option_names_it()
    {
        // Arrange
        using var scenario = IdentityScenario.WithIdentity();
        Dictionary<string, string> variables = new() { ["SOPS_AGE_KEY_FILE"] = scenario.FilePath };

        // Act
        var run = await Run(scenario.Home, scenario.Runner, ResolveAll, null, variables, "identity", "check");

        // Assert
        run.ShouldSucceed();
    }
}
