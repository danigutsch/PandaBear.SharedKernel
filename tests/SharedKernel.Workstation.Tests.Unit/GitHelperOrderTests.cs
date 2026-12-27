using System.Runtime.Versioning;
using static SharedKernel.Workstation.Tests.Unit.GitScenario;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>
/// Tests which helper Git asks first after the step added the managed one. Git itself answers, with a program for each helper that
/// returns its own name.
/// </summary>
[Trait(TestTraitNames.CapabilityName, "GitHome")]
[UnsupportedOSPlatform("windows")]
public sealed class GitHelperOrderTests
{
    [UnixTheory]
    [InlineData("[credential]\n helper = {all}\n", "", "all", "all")]
    [InlineData("[credential \"https://GIT.example.invalid/\"]\n helper = {host}\n", "", "host", "host")]
    [InlineData("[credential \"https://*.example.invalid\"]\n helper = {wild}\n", "", "wild", "wild")]
    [InlineData("[credential \"\"]\n helper = {empty}\n", "", "empty", "empty")]
    [InlineData("[credential \"https://git.example.invalid/team\"]\n helper = {team}\n", "/team/project", "team", "managed")]
    [InlineData("[credential \"/team/project\"]\n helper = {team}\n", "/team/project", "team", "managed")]
    [InlineData("[credential \"https://other.invalid\"]\n helper = {other}\n", "", "managed", "managed")]
    [InlineData("[credential]\n helper = {first}\n helper =\n", "", "managed", "managed")]
    public async Task A_helper_of_the_user_comes_first_where_it_applies(string config, string path, string expected, string elsewhere)
    {
        // Arrange
        using GitScenario git = new();
        git.WithConfig(config);

        // Act
        var step = await git.Apply();

        // Assert
        await git.ShouldAskFirst(Address + path, expected);
        await git.ShouldAskFirst(Address + "/another/project", elsewhere);
        await StepRun.ShouldBeSatisfied(step);
        step.Notes.Count.ShouldBe(elsewhere == "managed" ? 0 : 1);
    }

    [UnixTheory]
    [InlineData(Config, "[credential]\n helper = store --file example-secret\n", "credential.helper")]
    [InlineData(".gitconfig", "[credential \"https://one:example-secret@git.example.invalid\"]\n helper = \"!echo example-secret\"\n[credential]\n helper = \"!echo example-secret\"\n", "credential.helper")]
    [InlineData(".gitconfig", "[credential \"https://git.example.invalid\"]\n helper = cache\n", "credential.https://git.example.invalid.helper")]
    public async Task A_helper_of_the_user_that_keeps_the_managed_one_out_is_reported_without_its_value(string file, string config, string key)
    {
        // Arrange
        using GitScenario git = new();
        git.With(file, config);

        // Act
        var plan = git.Step();
        _ = await StepRun.Plan(plan);
        var apply = await git.Apply();

        // Assert
        var expected = $"{git.Home.PathOf(file)} already names a credential helper for {Address} with {key}. It stays in use, and Git never asks the managed one. Remove that setting to use the managed one.";
        plan.Notes.ShouldBe([expected]);
        apply.Notes.ShouldBe([expected]);
    }

    [UnixFact]
    public async Task A_helper_for_one_account_of_the_host_comes_first_for_that_account()
    {
        // Arrange
        using GitScenario git = new();
        git.WithConfig("[credential \"https://one@git.example.invalid\"]\n helper = {one}\n");

        // Act
        _ = await git.Apply();

        // Assert
        await git.ShouldAskFirst("https://one@git.example.invalid", "one");
        await git.ShouldAskFirst("https://two@git.example.invalid", "managed");
    }

    [UnixTheory]
    [InlineData("[credential]\n helper = {all}\n", "")]
    [InlineData("[credential \"https://git.example.invalid/team\"]\n helper = {team}\n", "before")]
    [InlineData("[alias]\n st = status\n", "after")]
    public async Task The_include_that_clears_helpers_clears_none_of_the_user(string config, string place)
    {
        // Arrange
        using GitScenario git = new();
        git.WithConfig(config);
        var body = IdentityInclude + git.Installed();

        // Act
        _ = await git.Apply();

        // Assert
        git.Installed().ShouldBe(DefaultsInclude + place switch
        {
            "before" => ResetInclude + body + HelperInclude,
            "after" => body + ResetInclude + HelperInclude,
            _ => body,
        });
    }

    [UnixFact]
    public async Task A_helper_that_the_user_adds_later_comes_first_after_the_next_run()
    {
        // Arrange
        using GitScenario git = new();
        _ = await git.Apply();
        git.WithConfig(git.Installed() + "[credential \"https://git.example.invalid/team\"]\n helper = {team}\n");

        // Act
        _ = await git.Apply();

        // Assert
        await git.ShouldAskFirst(Address + "/team/project", "team");
        await git.ShouldAskFirst(Address, "managed");
    }

    [UnixFact]
    public async Task A_helper_of_a_conditional_include_comes_first_in_its_repositories()
    {
        // Arrange
        using GitScenario git = new();
        git.WithConfig("[includeIf \"gitdir:~/work/\"]\n path = work\n[includeIf \"gitdir:~/none/\"]\n path = missing\n")
            .With(".config/git/work", "[credential]\n helper = {work}\n");

        // Act
        var step = await git.Apply();

        // Assert
        await git.ShouldAskFirst(Address, "work", "work/project");
        await git.ShouldAskFirst(Address, "managed");
        step.Notes.ShouldBeEmpty();
    }

    [UnixTheory]
    [InlineData("[credential \"https://git.example.invalid/team\"]\n helper = {team}\n", "names the credential helper credential.https://git.example.invalid/team.helper")]
    [InlineData("[credential]\n helper =\n", "clears the credential helpers for https://git.example.invalid with an empty credential.helper")]
    [InlineData("[includeIf \"gitdir:~/work/\"]\n path = ~/.config/git/work\n", "includes a file with credential helpers for some repositories (includeif.gitdir:~/work/.path)")]
    public async Task A_setting_in_the_other_file_of_the_user_that_the_order_defeats_is_reported(string local, string expected)
    {
        // Arrange
        using GitScenario git = new();
        git.With(".config/git/work", "[credential]\n helper = {work}\n").With(".gitconfig", local);
        var original = git.Home.Installed(".gitconfig");

        // Act
        var step = await git.Apply();

        // Assert
        step.Notes.ShouldHaveSingleItem().ShouldContain($"{git.Home.PathOf(".gitconfig")} {expected}", StringComparison.Ordinal);
        git.Home.Installed(".gitconfig").ShouldBe(original);
    }

    [UnixFact]
    public async Task A_note_has_neither_a_helper_nor_a_password_of_an_address()
    {
        // Arrange
        using GitScenario git = new();
        git.With(".gitconfig", "[credential \"https://one:example-password@git.example.invalid\"]\n helper = \"!echo example-command\"\n helper\n");

        // Act
        var step = git.Step();
        _ = await StepRun.Plan(step);

        // Assert
        var notes = string.Join('\n', step.Notes);
        notes.ShouldContain("https://***@git.example.invalid", StringComparison.Ordinal);
        notes.ShouldNotContain("example-password", StringComparison.Ordinal);
        notes.ShouldNotContain("example-command", StringComparison.Ordinal);
    }

    [UnixTheory]
    [InlineData("credential.https://example-token@git.example.invalid.helper", "credential.https://***@git.example.invalid.helper")]
    [InlineData("credential.https://one:example-token@git.example.invalid/a@b.helper", "credential.https://***@git.example.invalid/a@b.helper")]
    [InlineData("credential.https://one:a@example-token@git.example.invalid.helper", "credential.https://***@git.example.invalid.helper")]
    [InlineData("credential.example-token@git.example.invalid.helper", "credential.***@git.example.invalid.helper")]
    [InlineData("includeif.hasconfig:remote.*.url:https://example-token@git.example.invalid/**.path", "includeif.hasconfig:remote.*.url:https://***@git.example.invalid/**.path")]
    [InlineData("includeif.hasconfig:remote.*.url:example-token@git.example.invalid:a/**.path", "includeif.hasconfig:remote.*.url:***@git.example.invalid:a/**.path")]
    [InlineData("includeif.gitdir:~/work@home/.path", "includeif.gitdir:~/work@home/.path")]
    public void A_shown_key_has_no_user_information(string key, string expected)
    {
        // Arrange
        GitSetting setting = new(IsLocal: true, "file", key, null);

        // Act
        var shown = setting.ShownKey;

        // Assert
        shown.ShouldBe(expected);
    }

    [UnixFact]
    public async Task A_note_about_a_conditional_include_has_no_token_of_its_address()
    {
        // Arrange
        using GitScenario git = new();
        git.With(".gitconfig", "[includeIf \"hasconfig:remote.*.url:https://example-token@git.example.invalid/**\"]\n path = ~/.config/git/work\n")
            .With(".config/git/work", "[credential]\n helper = other\n");

        // Act
        var step = git.Step();
        _ = await StepRun.Plan(step);

        // Assert
        var notes = string.Join('\n', step.Notes);
        notes.ShouldContain("(includeif.hasconfig:remote.*.url:https://***@git.example.invalid/**.path)", StringComparison.Ordinal);
        notes.ShouldNotContain("example-token", StringComparison.Ordinal);
    }

    [UnixTheory]
    [InlineData("https://git.example.invalid")]
    [InlineData("https://one:example-password@git.example.invalid")]
    public async Task A_setting_that_git_refuses_is_never_an_argument(string scope)
    {
        // Arrange
        using GitScenario git = new();
        var seen = git.Home.PathOf("seen");
        git.WithConfig($"[credential \"{scope}\"]\n usehttppath = example\n");
        GitProgram program = new(git.Home.Home)
        {
            Executable = git.Home.Program("git", $"printf '%s\\n' \"$@\" >> '{seen}'\nexec /usr/bin/git \"$@\"\n"),
        };
        Func<Task> decide = async () => await Order(program).Decide(git.Home.PathOf(Config), TestContext.Current.CancellationToken);

        // Act
        var exception = await decide.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldStartWith($"Git refuses a credential setting of {git.Home.PathOf(Config)}: ", StringComparison.Ordinal);
        exception.Message.ShouldNotContain("example-password", StringComparison.Ordinal);
        git.Home.Installed("seen").ShouldNotContain("git.example.invalid", StringComparison.Ordinal);
    }

    [UnixFact]
    public async Task An_old_git_gets_no_credential_question()
    {
        // Arrange
        using GitScenario git = new();
        var seen = git.Home.PathOf("seen");
        git.WithConfig("[credential]\n helper = {all}\n");
        GitProgram program = new(git.Home.Home)
        {
            Executable = git.Home.Program("git", $"echo \"$@\" >> '{seen}'\n[ \"$1\" = --version ] && {{ echo 'git version 2.31.1'; exit 0; }}\nexec /usr/bin/git \"$@\"\n"),
        };
        Func<Task> decide = async () => await Order(program).Decide(git.Home.PathOf(Config), TestContext.Current.CancellationToken);

        // Act
        var exception = await decide.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe("Git 2.32 or later is needed to find the place of the credential helper. An older one would run the helpers of the user.");
        git.Home.Installed("seen").ShouldBe("--version\n");
    }

    [UnixFact]
    public async Task An_unsafe_temporary_directory_gets_no_credential_question()
    {
        // Arrange
        using GitScenario git = new();
        using HomeScenario shared = new();
        File.SetUnixFileMode(shared.Home, StuckScenario.Mode("777"));
        var seen = git.Home.PathOf("seen");
        GitProgram program = new(git.Home.Home)
        {
            Executable = git.Home.Program("git", $"echo \"$@\" >> '{seen}'\nexec /usr/bin/git \"$@\"\n"),
            Scratch = new ScratchDirectory(shared.Home),
        };
        Func<Task> decide = async () => await Order(program).Decide(git.Home.PathOf(Config), TestContext.Current.CancellationToken);

        // Act
        var exception = await decide.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldStartWith($"{shared.Home} cannot hold private files.", StringComparison.Ordinal);
        git.Home.Installed("seen").ShouldNotContain("credential fill", StringComparison.Ordinal);
    }

    [UnixFact]
    public async Task A_helper_key_without_a_value_is_reported_and_is_no_helper()
    {
        // Arrange
        using GitScenario git = new();
        git.WithConfig("[credential \"https://other.invalid\"]\n helper\n");

        // Act
        var step = await git.Apply();

        // Assert
        step.Notes.ShouldHaveSingleItem().ShouldBe(
            $"{git.Home.PathOf(Config)} has the key credential.https://other.invalid.helper without a value, which Git refuses. Give the key a value or remove it.");
        await git.ShouldAskFirst(Address, "managed");
    }

    [UnixFact]
    public async Task A_conditional_include_that_git_cannot_read_blocks_the_step()
    {
        // Arrange
        using GitScenario git = new();
        git.WithConfig("[includeIf \"gitdir:~/work/\"]\n path = work\n").With(".config/git/work", "[credential\n");

        // Act
        var observation = await StepRun.Plan(git.Step());

        // Assert
        observation.Reason!.ShouldContain($"Git cannot read {git.Home.PathOf(".config/git/work")}", StringComparison.Ordinal);
    }

    [UnixFact]
    public async Task No_helper_of_the_user_runs_while_the_order_is_decided()
    {
        // Arrange
        using GitScenario git = new();
        var trace = git.Home.PathOf("trace");
        git.WithConfig($"[credential]\n helper = \"!touch '{trace}';:\"\n");

        // Act
        _ = await git.Apply();

        // Assert
        File.Exists(trace).ShouldBeFalse();
    }
}
