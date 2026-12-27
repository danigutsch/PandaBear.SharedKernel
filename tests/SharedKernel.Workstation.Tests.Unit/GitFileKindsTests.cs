using System.Runtime.Versioning;
using System.Text;
using static SharedKernel.Workstation.Tests.Unit.GitFileScenario;
using static SharedKernel.Workstation.Tests.Unit.GitScenario;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests the kinds <c>git-template</c>, <c>git-include</c>, and <c>git-credential</c>.</summary>
[Trait(TestTraitNames.CapabilityName, "GitHome")]
[UnsupportedOSPlatform("windows")]
public sealed class GitFileKindsTests
{
    private static readonly HomeFilesDeclaration AliasBelowHome = new(
        [new HomeFile("credential", "helper", "git-credential"), new HomeFile("tool", "installed", "managed", executable: true, alias: "alias")],
        git: new GitDeclaration(Recovery, credentials: [new GitCredentialDeclaration(Address, "helper", "reset")]));

    [UnixTheory]
    [InlineData("", "~/.ssh/third.pub")]
    [InlineData("second third", "~/.ssh/second.pub")]
    public async Task A_template_gets_the_first_signing_key_that_exists(string existing, string expected)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(existing);
        using GitScenario git = new();
        foreach (var name in existing.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            git.With($".ssh/{name}.pub", "disposable");
        }

        // Act
        var report = await StepRun.Apply(TemplateStep(git));

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        git.Home.Installed(Target).ShouldContain($"signingKey = {expected}\n", StringComparison.Ordinal);
    }

    [UnixTheory]
    [InlineData("[user]\n name = Example\n email = one@example.invalid\n", null, false)]
    [InlineData("[user]\n name = Example\n", "[user]\n name = Example\n", false)]
    [InlineData("[user]\n name = Example\n", "[user\n", false)]
    [InlineData("[user]\n name = Example\n", "[user]\n name = Example\n email = one@example.invalid\n", true)]
    [InlineData("[alias]\n st = status\n", null, true)]
    public async Task A_template_replaces_a_name_only_when_the_identity_file_has_both_values(string original, string? identity, bool isReplaced)
    {
        // Arrange
        using GitScenario git = new();
        git.With(Target, original);
        if (identity is not null)
        {
            git.With(Identity, identity);
        }

        // Act
        var report = await StepRun.Apply(TemplateStep(git));

        // Assert
        report.IsComplete.ShouldBe(isReplaced);
        git.Home.Installed(Target).ShouldBe(isReplaced ? Template.Replace("{{gitSigningKey}}", "~/.ssh/third.pub", StringComparison.Ordinal) : original);
    }

    [UnixTheory]
    [InlineData("[user]\n\tname = Example\n", true)]
    [InlineData("[alias]\n\tst = status\n", false)]
    public async Task A_template_without_an_identity_file_must_have_the_installed_name_itself(string template, bool isReplaced)
    {
        // Arrange
        using GitScenario git = new();
        git.With(Target, "[user]\n name = Example\n[core]\n pager = cat\n");

        // Act
        var report = await StepRun.Apply(TemplateStep(git, template, new GitDeclaration(Recovery)));

        // Assert
        report.IsComplete.ShouldBe(isReplaced);
    }

    [UnixTheory]
    [InlineData("[user\n", "", "Git cannot read the rendered template.")]
    [InlineData("[alias]\n\tst = status\n", "[user\n", "Git cannot read the installed configuration. Correct it first.")]
    public async Task A_configuration_that_git_cannot_read_is_not_replaced(string template, string original, string expected)
    {
        // Arrange
        using GitScenario git = new();
        git.With(Target, original);

        // Act
        var observation = await StepRun.Plan(TemplateStep(git, template));

        // Assert
        observation.Reason.ShouldBe($"{Target}: {expected}");
    }

    [UnixTheory]
    [InlineData(null, "[include]\n\tpath = ~/shared\n")]
    [InlineData("[alias]\r\n st = status", "[include]\n\tpath = ~/shared\n[alias]\r\n st = status")]
    [InlineData("[include]\n\tpath = ~/shared\n[alias]\n st = status\n", "[include]\n\tpath = ~/shared\n[alias]\n st = status\n")]
    [InlineData("\ufeff[alias]\n", "\ufeff[include]\n\tpath = ~/shared\n[alias]\n")]
    [InlineData("\ufeff[include]\n\tpath = ~/shared\n", "\ufeff[include]\n\tpath = ~/shared\n")]
    public async Task An_include_is_put_first_once_and_keeps_the_rest(string? original, string expected)
    {
        // Arrange
        using GitScenario git = new();
        var step = IncludeStep(git, "[include]\n\tpath = ~/shared\n", original);

        // Act
        var report = await StepRun.Apply(step);

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        var content = await File.ReadAllBytesAsync(git.Home.PathOf(Target), TestContext.Current.CancellationToken);
        content.ShouldBe(Encoding.UTF8.GetBytes(expected));
    }

    [UnixTheory]
    [InlineData("", null, "must be a Git configuration that ends with a complete line.")]
    [InlineData("[include]\n\tpath = ~/shared", null, "must be a Git configuration that ends with a complete line.")]
    [InlineData("[include\n", null, "must be a Git configuration that ends with a complete line.")]
    [InlineData("[include]\n\tpath = ~/shared\n", "[user\n", "Git cannot read the installed configuration after the source, so it was kept.")]
    public async Task An_include_that_git_could_not_read_is_refused(string source, string? original, string expected)
    {
        // Arrange
        using GitScenario git = new();
        var step = IncludeStep(git, source, original);

        // Act
        var observation = await StepRun.Plan(step);

        // Assert
        observation.Reason!.ShouldContain(expected, StringComparison.Ordinal);
    }

    [UnixTheory]
    [InlineData("!~/bin/tool git-credential")]
    [InlineData("\n\thelper = /bin/sh")]
    [InlineData("!~/installed get")]
    public async Task A_helper_whose_program_exists_is_installed(string helper)
    {
        // Arrange
        using GitScenario git = new();
        git.With("bin/tool", string.Empty);
        File.SetUnixFileMode(git.Home.PathOf("bin/tool"), HomeFileModes.OwnerOnlyDirectory);

        // Act
        var report = await StepRun.Apply(CredentialStep(git, $"[credential \"{Address}\"]\n\thelper = {helper}\n"));

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure() ?? report.Steps[0].Observed.Reason);
    }

    [UnixFact]
    public async Task A_helper_below_a_directory_with_a_space_is_installed_when_a_backslash_stands_before_the_space()
    {
        // Arrange
        using GitScenario git = new();
        git.With("program files/tool", string.Empty);
        File.SetUnixFileMode(git.Home.PathOf("program files/tool"), HomeFileModes.OwnerOnlyDirectory);
        var helper = git.Home.PathOf("program files/tool").Replace(" ", @"\\ ", StringComparison.Ordinal);

        // Act
        var report = await StepRun.Apply(CredentialStep(git, $"[credential \"{Address}\"]\n\thelper = {helper} get\n"));

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure() ?? report.Steps[0].Observed.Reason);
    }

    [UnixTheory]
    [InlineData("linked", "/bin/sh")]
    [InlineData("linked", "installed")]
    [InlineData("linked", "~/bin/installed")]
    [InlineData("second", "installed")]
    [InlineData("alias", "installed")]
    [InlineData("{home}/bin/linked", "installed")]
    [InlineData("{home}/bin/installed", "/bin/sh")]
    [InlineData("{home}//bin/installed", "/bin/sh")]
    public async Task A_helper_whose_program_is_a_declared_link_is_installed_together_with_the_link(string helper, string target)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(helper);
        ArgumentNullException.ThrowIfNull(target);
        using GitScenario git = new();

        // Act
        var report = await StepRun.Apply(LinkedCredentialStep(git, helper, target));

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure() ?? report.Steps[0].Observed.Reason);
        new FileInfo(git.Home.PathOf("bin/linked")).LinkTarget.ShouldBe(target.Replace("~", git.Home.Home, StringComparison.Ordinal));
        new FileInfo(git.Home.PathOf("bin/alias")).LinkTarget.ShouldBe("installed");
        new FileInfo(git.Home.PathOf("bin/second")).LinkTarget.ShouldBe("linked");
        git.Home.PathOf("helper").ShouldExistAsFile();
    }

    [UnixTheory]
    [InlineData("linked", "missing", "that is missing")]
    [InlineData("linked", "/nonexistent/helper", "that is missing")]
    [InlineData("second", "/nonexistent/helper", "that is missing")]
    [InlineData("linked", "second", "that is missing")]
    [InlineData("linked", "/usr", "that is missing")]
    [InlineData("linked", "/etc/passwd", "that is not executable")]
    public async Task A_helper_whose_declared_link_leads_to_no_program_is_refused(string helper, string target, string expected)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(helper);
        ArgumentNullException.ThrowIfNull(target);
        using GitScenario git = new();

        // Act
        var observation = await StepRun.Plan(LinkedCredentialStep(git, helper, target));

        // Assert
        observation.Reason!.ShouldStartWith("helper: The source credential names a helper ", StringComparison.Ordinal);
        observation.Reason!.ShouldContain(expected, StringComparison.Ordinal);
    }

    [UnixTheory]
    [InlineData("installed")]
    [InlineData("alias")]
    [InlineData("linked")]
    [InlineData("second")]
    [InlineData("{home}//bin/installed")]
    [InlineData("{home}/./bin/installed")]
    [InlineData("{home}/bin/../bin/installed")]
    [InlineData("{home}/bin//linked")]
    public async Task A_helper_whose_declared_program_is_not_executable_is_refused(string helper)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(helper);
        using GitScenario git = new();

        // Act
        var observation = await StepRun.Plan(LinkedCredentialStep(git, helper, "installed", isExecutable: false));

        // Assert
        observation.Reason.ShouldBe("helper: The source credential names a helper whose program is a file that is not executable.");
    }

    [UnixFact]
    public async Task A_helper_behind_a_link_that_may_lead_to_nothing_is_still_refused()
    {
        // Arrange
        using GitScenario git = new();

        // Act
        var observation = await StepRun.Plan(LinkedCredentialStep(git, "linked", "/nonexistent/helper", mayBeMissing: true));

        // Assert
        observation.Reason.ShouldBe("helper: The source credential names a helper whose program is a file that is missing.");
    }

    [UnixFact]
    public async Task A_link_whose_name_is_taken_installs_no_credential_file()
    {
        // Arrange
        using GitScenario git = new();
        git.With("bin/linked", "of the user");

        // Act
        var report = await StepRun.Apply(LinkedCredentialStep(git, "linked", "installed"));

        // Assert
        report.Steps[0].Observed.Reason.ShouldBe("bin/linked: Another entry has the name of the link, and was kept. Move it away first.");
        git.Home.PathOf("helper").ShouldNotExistAsFile();
        git.Home.Installed("bin/linked").ShouldBe("of the user");
    }

    [UnixFact]
    public async Task A_helper_can_be_an_alias_directly_below_the_home_directory()
    {
        // Arrange
        using GitScenario git = new();
        git.Home.WithSource("credential", $"[credential \"{Address}\"]\n\thelper = !~/alias get\n").WithSource("tool", "#!/bin/sh\n");

        // Act
        var report = await StepRun.Apply(git.Home.Step(AliasBelowHome));

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure() ?? report.Steps[0].Observed.Reason);
        new FileInfo(git.Home.PathOf("alias")).LinkTarget.ShouldBe("installed");
    }

    [UnixFact]
    public async Task An_alias_of_a_home_directory_that_is_the_root_leads_to_its_file()
    {
        // Arrange
        using GitScenario git = new();
        GitCredentialKind kind = new(new GitProgram(git.Home.Home), AliasBelowHome.Git!.Credentials, AliasBelowHome);
        var source = Encoding.UTF8.GetBytes($"[credential \"{Address}\"]\n\thelper = !~/alias get\n");

        // Act
        var content = await kind.Render(new HomeFileContext("/", AliasBelowHome.Files[0], source, null), TestContext.Current.CancellationToken);

        // Assert
        content.ToArray().ShouldBe(source);
    }

    [UnixTheory]
    [InlineData("!~/bin/missing get", "that is missing")]
    [InlineData("/nonexistent/helper get", "that is missing")]
    [InlineData("!~/bin/plain get", "that is not executable")]
    [InlineData("cache --timeout 60", "must start with the plain absolute path")]
    [InlineData("!tool get", "must start with the plain absolute path")]
    [InlineData("~/bin/plain", "must start with the plain absolute path")]
    [InlineData("!~/../tool get", "must start with the plain absolute path")]
    [InlineData("!/bin/$NAME get", "must start with the plain absolute path")]
    [InlineData("!f() { echo; }; f", "must start with the plain absolute path")]
    [InlineData(@"/bin/s\\h get", "Only a space may follow a backslash")]
    [InlineData(@"/nonexistent/program\\ files/helper get", "that is missing")]
    public async Task A_helper_that_git_could_not_start_is_refused(string helper, string expected)
    {
        // Arrange
        using GitScenario git = new();
        git.Home.WithInstalled("bin/plain", string.Empty, HomeFileModes.OwnerOnly);

        // Act
        var observation = await StepRun.Plan(CredentialStep(git, $"[credential \"{Address}\"]\n\thelper = \"{helper}\"\n"));

        // Assert
        observation.Reason!.ShouldStartWith("helper: The source credential names a helper ", StringComparison.Ordinal);
        observation.Reason!.ShouldContain(expected, StringComparison.Ordinal);
        observation.Reason!.ShouldNotContain(helper, StringComparison.Ordinal);
        observation.Reason!.ShouldNotContain("bin/", StringComparison.Ordinal);
    }

    [UnixTheory]
    [InlineData("[credential\n", "Git cannot read the source credential.")]
    [InlineData("", "must set only credential.https://git.example.invalid.helper, with a value.")]
    [InlineData("[credential]\n\thelper = /bin/sh\n", "must set only credential.https://git.example.invalid.helper, with a value.")]
    [InlineData("[credential \"https://git.example.invalid\"]\n\thelper\n", "must set only credential.https://git.example.invalid.helper, with a value.")]
    public async Task A_credential_file_with_other_settings_is_refused(string source, string expected)
    {
        // Arrange
        using GitScenario git = new();

        // Act
        var observation = await StepRun.Plan(CredentialStep(git, source));

        // Assert
        observation.Reason!.ShouldContain(expected, StringComparison.Ordinal);
    }
}
