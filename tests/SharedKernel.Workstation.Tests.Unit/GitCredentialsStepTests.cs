using System.Runtime.Versioning;
using static SharedKernel.Workstation.Tests.Unit.GitCredentialsScenario;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests that a value of a decrypted document reaches the credential helper of Git, and nothing else.</summary>
[Trait(TestTraitNames.CapabilityName, "GitCredentials")]
[UnsupportedOSPlatform("windows")]
public sealed class GitCredentialsStepTests
{
    [UnixFact]
    public async Task A_delivered_token_is_only_with_the_helper_of_git()
    {
        // Arrange
        using var scenario = new GitCredentialsScenario().WithStore();
        var step = scenario.Step();

        // Act
        var plan = await StepRun.Plan(step);
        var isUntouched = !File.Exists(scenario.Home.PathOf(Kept));
        var report = await StepRun.Apply(step);

        // Assert
        isUntouched.ShouldBeTrue();
        plan.Descriptions().ShouldBe(["store the credential of someone for https://forge.example.invalid", $"record the delivery in {Receipt}"]);
        report.IsComplete.ShouldBeTrue(report.Failure());
        scenario.Home.Installed(Kept).ShouldBe($"https://someone:{Secret}@forge.example.invalid\n");
        scenario.Home.Installed(Receipt).ShouldNotContain(Secret, StringComparison.Ordinal);
        scenario.Home.Installed(Receipt).ShouldContain($"\"revision\":\"{Revision}\"", StringComparison.Ordinal);
        scenario.Home.ModeOf(Receipt).ShouldBe(HomeFileModes.OwnerOnly);
        await StepRun.ShouldBeSatisfied(step);
    }

    [UnixFact]
    public async Task A_rotated_token_replaces_the_kept_one()
    {
        // Arrange
        using var scenario = new GitCredentialsScenario().WithStore();
        _ = await StepRun.Apply(scenario.Step());
        var rotated = scenario.Step("\"rotated-token-91c2\"", "revision-2");

        // Act
        var wasDelivered = await scenario.IsDelivered("revision-2");
        var report = await StepRun.Apply(rotated);

        // Assert
        wasDelivered.ShouldBeFalse("a new revision of the encrypted file is a new delivery");
        report.Steps[0].Observed.Descriptions().ShouldBe(["replace the credential of someone for https://forge.example.invalid", $"record the delivery in {Receipt}"]);
        report.IsComplete.ShouldBeTrue(report.Failure());
        scenario.Home.Installed(Kept).ShouldBe("https://someone:rotated-token-91c2@forge.example.invalid\n");
        var isDelivered = await scenario.IsDelivered("revision-2");
        isDelivered.ShouldBeTrue();
    }

    [UnixFact]
    public async Task The_token_is_neither_an_argument_nor_a_variable_of_the_helper()
    {
        // Arrange
        using GitCredentialsScenario scenario = new();
        var seen = scenario.Home.PathOf("seen");
        var helper = scenario.Home.Program("helper", $"{{ echo \"$@\"; env; }} >> {seen}\ncat > /dev/null");
        _ = scenario.WithHelper(helper);

        // Act
        var report = await StepRun.Apply(scenario.Step());
        var heard = await File.ReadAllTextAsync(seen, TestContext.Current.CancellationToken);

        // Assert
        heard.ShouldContain("store", "the helper was asked to keep the credential");
        heard.ShouldNotContain(Secret, StringComparison.Ordinal);
        report.IsComplete.ShouldBeFalse("a helper that keeps nothing is a failed delivery");
        report.Failure().ShouldBe("error: Git did not keep the credential for https://forge.example.invalid: its credential helper stores nothing, or answers another password.");
        File.Exists(scenario.Home.PathOf(Receipt)).ShouldBeFalse();
    }

    [UnixFact]
    public async Task Without_a_credential_helper_nothing_is_given_to_git()
    {
        // Arrange
        using GitCredentialsScenario scenario = new();
        _ = scenario.Home.WithInstalled(".gitconfig", "[credential]\n\thelper =\n");

        // Act
        var plan = await StepRun.Plan(scenario.Step());

        // Assert
        plan.Reason.ShouldBe("Git has no credential helper for https://forge.example.invalid, so it would keep nothing. Give the account one first, such as with homeFiles.git.credentials.");
    }

    [UnixTheory]
    [InlineData("\"\"")]
    [InlineData("\"two\\nlines\"")]
    [InlineData("8443")]
    [InlineData("{ \"value\": \"nested\" }")]
    public async Task A_value_that_cannot_be_a_password_blocks_the_step_and_is_not_shown(string token)
    {
        // Arrange
        using var scenario = new GitCredentialsScenario().WithStore();

        // Act
        var plan = await StepRun.Plan(scenario.Step(token));

        // Assert
        plan.Reason.ShouldBe("The member forge.token of the decrypted document must be a text that is not empty and has no control character.");
        File.Exists(scenario.Home.PathOf(Kept)).ShouldBeFalse();
    }

    [UnixFact]
    public async Task A_delivery_is_known_without_the_document_until_git_loses_the_credential()
    {
        // Arrange
        using var scenario = new GitCredentialsScenario().WithStore();
        var before = await scenario.IsDelivered(Revision);
        _ = await StepRun.Apply(scenario.Step());

        // Act
        var after = await scenario.IsDelivered(Revision);
        var other = await scenario.IsDelivered("revision-2");
        File.Delete(scenario.Home.PathOf(Kept));
        var lost = await scenario.IsDelivered(Revision);

        // Assert
        (before, after, other, lost).ShouldBe((false, true, false, false));
    }

    [UnixFact]
    public async Task Without_a_revision_nothing_is_recorded()
    {
        // Arrange
        using var scenario = new GitCredentialsScenario().WithStore();

        // Act
        var report = await StepRun.Apply(scenario.Step($"\"{Secret}\"", revision: null));

        // Assert
        report.Steps[0].Observed.Descriptions().ShouldBe(["store the credential of someone for https://forge.example.invalid"]);
        File.Exists(scenario.Home.PathOf(Receipt)).ShouldBeFalse();
    }

    [Theory]
    [InlineData("../receipt", "https://forge.example.invalid", "someone", "forge.token", "receipt must be a path below the home directory with / separators and without empty, . or .. segments.")]
    [InlineData("receipt", "http://forge.example.invalid", "someone", "forge.token", "credentials[0].address must be https:// and a lowercase host, with a port at most.")]
    [InlineData("receipt", "https://forge.example.invalid/owner", "someone", "forge.token", "credentials[0].address must be https:// and a lowercase host, with a port at most.")]
    [InlineData("receipt", "https://forge.example.invalid", "some one", "forge.token", "credentials[0].userName must be letters, digits, ., _, -, and @, and not start with -.")]
    [InlineData("receipt", "https://forge.example.invalid", "someone", "forge..token", "credentials[0].member must be names of letters, digits, _, and - with . between them.")]
    public void A_declaration_outside_the_rules_names_its_problem(string receipt, string address, string userName, string member, string expected)
    {
        // Arrange
        GitCredentialsDeclaration declaration = new(receipt, [new StoredCredential(address, userName, member)]);

        // Act
        var problem = declaration.Problem;

        // Assert
        problem.ShouldBe(expected);
    }

    [Fact]
    public void A_user_name_is_declared_once_for_an_address()
    {
        // Arrange
        GitCredentialsDeclaration declaration = new("receipt", [Forge, new StoredCredential(Forge.Address, Forge.UserName, "other.token")]);

        // Act
        var problem = declaration.Problem;

        // Assert
        problem.ShouldBe("credentials names someone of https://forge.example.invalid more than once.");
    }

    [Fact]
    public void A_declaration_without_credentials_is_refused()
    {
        // Arrange
        GitCredentialsDeclaration declaration = new("receipt", []);

        // Act
        var problem = declaration.Problem;

        // Assert
        problem.ShouldBe("credentials must have at least one credential.");
    }
}
