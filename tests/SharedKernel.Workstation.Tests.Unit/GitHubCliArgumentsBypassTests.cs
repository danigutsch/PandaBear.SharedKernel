namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>
/// Tests that no spelling that the option parser of the GitHub CLI accepts gets another host past the bridge, and that common commands
/// still pass. In a command line of these tests <c>|</c> separates the arguments.
/// </summary>
[Trait(TestTraitNames.CapabilityName, "GitHubCliBridge")]
public sealed class GitHubCliArgumentsBypassTests
{
    [Theory]
    [InlineData("pr|list|-cRother.example.invalid/o/r")]
    [InlineData("pr|list|-cR|other.example.invalid/o/r")]
    [InlineData("pr|list|-cR=other.example.invalid/o/r")]
    [InlineData("pr|list|-cR|o/r")]
    [InlineData("repo|create|x|-pother.ghe.com/o/r")]
    [InlineData("auth|status|-ah|other.example.invalid")]
    [InlineData("auth|status|-ahother.example.invalid")]
    public void A_group_of_short_options_that_could_name_a_host_is_refused(string commandLine)
    {
        // Arrange
        var arguments = BridgedCommandLine.Split(commandLine);

        // Act
        var passes = BridgedCommandLine.Passes(arguments);

        // Assert
        passes.ShouldBeFalse();
    }

    [Theory]
    [InlineData("pr|list|--rep|other.example.invalid/o/r")]
    [InlineData("pr|list|--rep=o/r")]
    [InlineData("api|--host=other.example.invalid|user")]
    [InlineData("auth|login|--insecure")]
    public void An_abbreviation_of_a_checked_option_is_refused(string commandLine)
    {
        // Arrange
        var arguments = BridgedCommandLine.Split(commandLine);

        // Act
        var passes = BridgedCommandLine.Passes(arguments);

        // Assert
        passes.ShouldBeFalse();
    }

    [Theory]
    [InlineData("repo|clone|other.example.invalid:o/r")]
    [InlineData("repo|clone|x@other.example.invalid:o/r")]
    [InlineData("repo|clone|x@github.com@other.example.invalid:o/r")]
    [InlineData("repo|clone|other:o/r")]
    [InlineData("repo|clone|HTTPS://other.example.invalid/o/r")]
    [InlineData("repo|clone|git+ssh://git@other.example.invalid/o/r")]
    [InlineData("repo|clone|https://github.com@other.example.invalid/o/r")]
    [InlineData("repo|clone|https://github.com.example.invalid/o/r")]
    [InlineData("repo|clone|//other.example.invalid/o/r")]
    [InlineData("repo|clone|--|other.example.invalid/o/r")]
    [InlineData("repo|clone|o/r|--|--repo|other.example.invalid/o/r")]
    [InlineData("label|clone|internal/o/r")]
    [InlineData("issue|transfer|1|internal/o/r")]
    [InlineData("repo|sync|--source|internal/o/r")]
    [InlineData("repo|create|x|--template=other.example.invalid/o/r")]
    [InlineData("pr|view|https://other.example.invalid/o/r/pull/1")]
    [InlineData("secret|set|NAME|--org|o|--repos|o/r,internal/o/r")]
    public void A_word_that_names_another_host_is_refused(string commandLine)
    {
        // Arrange
        var arguments = BridgedCommandLine.Split(commandLine);

        // Act
        var passes = BridgedCommandLine.Passes(arguments);

        // Assert
        passes.ShouldBeFalse();
    }

    [Theory]
    [InlineData("api|--jq|--repo|--hostname=other.example.invalid|user")]
    [InlineData("api|--jq|--hostname|--hostname=other.example.invalid|user")]
    [InlineData("api|--jq|-R|--hostname=other.example.invalid|user")]
    [InlineData("repo|view|--jq|--title|other.example.invalid:o/r")]
    [InlineData("repo|view|--json|--title|other.example.invalid:o/r")]
    [InlineData("repo|clone|--|--title|other.example.invalid:o/r")]
    [InlineData("--unknown|search|repo|clone|other.example.invalid:o/r")]
    [InlineData("-R|o/r|pr|list")]
    public void An_option_that_another_one_consumes_hides_nothing(string commandLine)
    {
        // Arrange
        var arguments = BridgedCommandLine.Split(commandLine);

        // Act
        var passes = BridgedCommandLine.Passes(arguments);

        // Assert
        passes.ShouldBeFalse();
    }

    [Theory]
    [InlineData("o")]
    [InlineData("o/")]
    [InlineData("/o/r")]
    [InlineData("o/r/x/y")]
    [InlineData("o/r,other.example.invalid/o/r")]
    [InlineData("https://github.com/o/r,other.ghe.com/o/r")]
    [InlineData("GitHub.com/o/r")]
    [InlineData("=o/r")]
    [InlineData("o /r")]
    [InlineData("--draft")]
    public void A_repository_value_that_is_not_a_repository_of_the_host_is_refused(string value)
    {
        // Arrange
        string[][] spellings = [["--repo", value], ["--repo=" + value], ["-R", value], ["-R=" + value]];

        // Act
        var passing = spellings.Where(static spelling => BridgedCommandLine.Passes(["pr", "list", .. spelling])).Select(static spelling => spelling[0]).ToArray();

        // Assert
        passing.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("pr|list|-Ro/r")]
    [InlineData("pr|list|-R=github.com/o/r")]
    [InlineData("pr|list|-R|https://github.com/o/r")]
    [InlineData("pr|list|-R|git@github.com:o/r")]
    [InlineData("repo|clone|github.com:o/r")]
    [InlineData("pr|create|--draft|--title|fix: read a/b|--body|see https://other.example.invalid/a|--base|main")]
    [InlineData("pr|create|--title=fix: Read a/b|-b|see https://other.example.invalid/a|-tRename: x")]
    [InlineData("pr|checkout|feature/a/b")]
    [InlineData("pr|view|https://github.com/o/r/pull/1")]
    [InlineData("issue|list|--label|type:bug|--json|number,title|--jq|.[] | .title")]
    [InlineData("api|-H|Accept: application/vnd.github+json|-f|title=fix: a/b|repos/o/r/issues?since=2026-01-01T00:00:00Z")]
    [InlineData("api|--hostname|github.com|graphql|-f|query={ viewer { login } }")]
    [InlineData("search|issues|repo:o/r is:open")]
    [InlineData("search|issues|--|-label:bug")]
    [InlineData("secret|set|NAME|--org|o|--repos|o/r,o/s")]
    [InlineData("release|upload|v1|dist/a/b.zip")]
    [InlineData("auth|refresh|-s|read:org,admin:public_key")]
    public void A_common_command_for_the_declared_host_passes(string commandLine)
    {
        // Arrange
        var arguments = BridgedCommandLine.Split(commandLine);

        // Act
        var passes = BridgedCommandLine.Passes(arguments);

        // Assert
        passes.ShouldBeTrue();
    }
}
