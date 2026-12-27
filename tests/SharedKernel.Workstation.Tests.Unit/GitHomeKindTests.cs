using System.Runtime.Versioning;
using static SharedKernel.Workstation.Tests.Unit.GitScenario;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests what the kind <c>git-home</c> adds to the global configuration, and that every setting of the user stays.</summary>
[Trait(TestTraitNames.CapabilityName, "GitHome")]
[UnsupportedOSPlatform("windows")]
public sealed class GitHomeKindTests
{
    [UnixFact]
    public async Task A_new_configuration_has_only_the_managed_includes()
    {
        // Arrange
        using GitScenario git = new();

        // Act
        var step = await git.Apply();

        // Assert
        git.Installed().ShouldBe(DefaultsInclude + IdentityInclude + ResetInclude + HelperInclude);
        await git.ShouldHaveValue("alias.default", "status");
        await StepRun.ShouldBeSatisfied(step);
        step.Notes.ShouldBeEmpty();
    }

    [UnixFact]
    public async Task Each_of_two_addresses_gets_its_own_managed_helper_and_a_second_run_changes_nothing()
    {
        // Arrange
        using GitScenario git = new();

        // Act
        var step = await git.ApplyTwoHelpers();

        // Assert
        git.Installed().ShouldBe(DefaultsInclude + IdentityInclude + ResetInclude + HelperInclude + OtherIncludes);
        await git.ShouldAskFirst(Address, "managed");
        await git.ShouldAskFirst(OtherAddress, "other");
        await StepRun.ShouldBeSatisfied(step);
        step.Notes.ShouldBeEmpty();
    }

    [UnixFact]
    public async Task Without_a_declared_credential_no_helper_is_included()
    {
        // Arrange
        using GitScenario git = new();

        // Act
        _ = await git.Apply(hasCredential: false);

        // Assert
        git.Installed().ShouldBe(DefaultsInclude + IdentityInclude);
    }

    [UnixTheory]
    [InlineData("[alias]\n\tst = status --short\n")]
    [InlineData("[alias]\r\n\tst = status --short\r\n; caf\u00e9\r\n")]
    [InlineData("[alias] st = status --short # why\n\n\n")]
    public async Task Every_byte_of_the_user_stays_and_wins_over_the_defaults(string original)
    {
        // Arrange
        using GitScenario git = new();
        git.WithConfig(original);

        // Act
        _ = await git.Apply();

        // Assert
        git.Installed().ShouldBe(DefaultsInclude + IdentityInclude + original + ResetInclude + HelperInclude);
        await git.ShouldHaveValue("alias.st", "status --short");
        await git.ShouldHaveValue("alias.default", "status");
    }

    [UnixFact]
    public async Task A_byte_order_mark_stays_first()
    {
        // Arrange
        using GitScenario git = new();
        git.WithConfig("\ufeff[alias]\n\tst = status --short\n");

        // Act
        var step = await git.Apply();

        // Assert
        var content = await File.ReadAllBytesAsync(git.Home.PathOf(Config), TestContext.Current.CancellationToken);
        content.AsSpan().StartsWith("\ufeff[include]"u8).ShouldBeTrue();
        content.AsSpan(3).IndexOf("\ufeff"u8).ShouldBe(-1);
        await git.ShouldHaveValue("alias.st", "status --short");
        await StepRun.ShouldBeSatisfied(step);
    }

    [UnixFact]
    public async Task An_inline_identity_stays_until_the_identity_file_exists()
    {
        // Arrange
        const string original = "[User]\n Name = Example One\n Email = one@example.invalid\n signingKey = ~/.ssh/own.pub\n[alias]\n st = status\n";
        using GitScenario git = new();
        git.WithConfig(original);

        // Act
        _ = await git.Apply();
        var before = (await git.Value("user.name"), await git.Value("user.email"), await git.Value("user.signingkey"));
        git.With(Identity, "[user]\n name = Example Two\n email = two@example.invalid\n signingKey = ~/.ssh/other.pub\n");
        var after = (await git.Value("user.name"), await git.Value("user.email"), await git.Value("user.signingkey"));

        // Assert
        before.ShouldBe(("Example One", "one@example.invalid", "~/.ssh/own.pub"));
        after.ShouldBe(("Example Two", "two@example.invalid", "~/.ssh/own.pub"));
    }

    [UnixFact]
    public async Task A_declared_signing_key_at_the_start_yields_to_the_identity_file()
    {
        // Arrange
        using GitScenario git = new();
        git.WithConfig("# Example\n[user]\n\tsigningKey = \"~/.ssh/declared.pub\"\n").With(Identity, "[user]\n signingKey = ~/.ssh/other.pub\n");

        // Act
        _ = await git.Apply(hasCredential: true, "~/.ssh/declared.pub");

        // Assert
        await git.ShouldHaveValue("user.signingkey", "~/.ssh/other.pub");
    }

    [UnixTheory]
    [InlineData("[user]\n name = One\n name = Two\n")]
    [InlineData("[alias]\n st = status\n[user]\n name = Two\n")]
    [InlineData("[user]\n email = one@example.invalid \\\n more\n name = Two\n")]
    [InlineData("[user] name = Two\n")]
    public async Task A_name_that_the_user_set_as_an_override_wins_over_the_identity_file(string original)
    {
        // Arrange
        using GitScenario git = new();
        git.WithConfig(original).With(Identity, "[user]\n name = Commissioned\n");

        // Act
        _ = await git.Apply();

        // Assert
        await git.ShouldHaveValue("user.name", "Two");
    }

    [UnixTheory]
    [InlineData("~/.config/git/./identity")]
    [InlineData("identity")]
    public async Task An_include_of_the_identity_by_the_user_is_not_added_again(string path)
    {
        // Arrange
        using GitScenario git = new();
        git.WithConfig($"[include]\n path = {path}\n[user]\n name = Override\n");

        // Act
        _ = await git.Apply();

        // Assert
        git.Installed().ShouldNotContain(IdentityInclude, StringComparison.Ordinal);
        await git.ShouldHaveValue("user.name", "Override");
    }

    [UnixTheory]
    [InlineData("[user]\n email = one@example.invalid")]
    [InlineData("[user]\n email = one@example.invalid\\")]
    [InlineData("[alias]\n st = status\n[user]\n email = one@example.invalid")]
    [InlineData("[alias]\n st = status\n[user]\n email = one@example.invalid\\\n")]
    [InlineData("[user]\n email = one@example.invalid\n[include]")]
    public async Task An_unfinished_last_line_is_not_joined_to_an_include(string original)
    {
        // Arrange
        using GitScenario git = new();
        git.WithConfig(original);

        // Act
        var step = await git.Apply();

        // Assert
        await git.ShouldHaveValue("user.email", "one@example.invalid");
        await git.ShouldAskFirst(Address, "managed");
        await StepRun.ShouldBeSatisfied(step);
    }

    [UnixFact]
    public async Task Managed_includes_that_the_user_moved_are_put_back()
    {
        // Arrange
        using GitScenario git = new();
        git.WithConfig(HelperInclude + "[alias]\n st = status --short\n" + ResetInclude + DefaultsInclude + DefaultsInclude + IdentityInclude);

        // Act
        _ = await git.Apply();

        // Assert
        git.Installed().ShouldBe(DefaultsInclude + "[alias]\n st = status --short\n" + IdentityInclude + ResetInclude + HelperInclude);
    }

    [UnixTheory]
    [InlineData("# path = ~/.config/example/git-defaults\n[alias]\n st = status\n")]
    [InlineData("[alias]\n st = status \\\n path = ~/.config/example/git-defaults\n")]
    public async Task Text_that_only_looks_like_an_include_stays(string original)
    {
        // Arrange
        using GitScenario git = new();
        git.WithConfig(original);

        // Act
        _ = await git.Apply();

        // Assert
        git.Installed().ShouldBe(DefaultsInclude + IdentityInclude + original + ResetInclude + HelperInclude);
    }

    [UnixTheory]
    [InlineData("[alias\n", "Git cannot read")]
    [InlineData("[credential]\n useHttpPath = sometimes\n", "bad boolean config value 'sometimes' for 'credential.usehttppath'")]
    public async Task A_configuration_that_git_refuses_blocks_the_step_and_stays(string original, string expected)
    {
        // Arrange
        using GitScenario git = new();
        git.WithConfig(original);

        // Act
        var report = await StepRun.Apply(git.Step());

        // Assert
        report.Steps[0].Observed.Reason!.ShouldStartWith(".config/git/config: ", StringComparison.Ordinal);
        report.Steps[0].Observed.Reason!.ShouldContain(expected, StringComparison.Ordinal);
        git.Installed().ShouldBe(original);
    }

    [UnixFact]
    public async Task Defaults_that_git_cannot_read_are_not_installed()
    {
        // Arrange
        using GitScenario git = new();
        git.Home.WithSource("git-defaults", "[alias\n");

        // Act
        var observation = await StepRun.Plan(git.Step());

        // Assert
        observation.Reason.ShouldBe(".config/git/config: Git cannot read the source git-defaults.");
    }

    [UnixFact]
    public async Task Settings_that_are_too_large_to_check_name_their_file()
    {
        // Arrange
        using GitScenario git = new();
        git.WithConfig(string.Concat(Enumerable.Range(0, 2000).Select(static index => $"[credential \"https://host{index}.example.invalid\"]\n helper = {new string('h', 80)}\n")));

        // Act
        var observation = await StepRun.Plan(git.Step());

        // Assert
        observation.Reason!.ShouldContain($"bytes about {git.Home.PathOf(Config)}", StringComparison.Ordinal);
    }

    [UnixFact]
    public async Task A_configuration_that_is_too_large_is_refused()
    {
        // Arrange
        using GitScenario git = new();
        git.WithConfig("#" + new string('x', 2 * 1024 * 1024) + "\n");

        // Act
        var observation = await StepRun.Plan(git.Step());

        // Assert
        observation.Reason.ShouldBe(".config/git/config: The configuration would be larger than 2 MiB.");
    }
}
