using System.Runtime.Versioning;
using SharedKernel.GitHubApp;

namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>Tests <c>git-token-file</c>, the credential helper of Git that answers with the token of a file.</summary>
[Trait(TestTraitNames.CapabilityName, "WorkstationCommands")]
public sealed class GitTokenFileCommandTests
{
    [Theory]
    [InlineData("protocol=https\nhost=forge.example.invalid\n")]
    [InlineData("protocol=https\nhost=forge.example.invalid\nusername=example-agent\n")]
    [InlineData("protocol=https\nhost=Forge.Example.invalid\npath=owner/repository.git\n")]
    public async Task The_token_is_answered_for_the_user_of_the_address(string description)
    {
        // Arrange
        using var scenario = new GitTokenFileScenario();

        // Act
        var run = await scenario.Ask("get", description);

        // Assert
        run.ShouldSucceedQuietly().Output.ShouldBe($"username=example-agent\npassword={GitTokenFileScenario.Token}\n");
    }

    [Theory]
    [InlineData("protocol=http\nhost=forge.example.invalid\n")]
    [InlineData("protocol=https\nhost=other.example.invalid\n")]
    [InlineData("protocol=https\nhost=forge.example.invalid:8443\n")]
    [InlineData("protocol=https\nhost=forge.example.invalid.other.invalid\n")]
    [InlineData("protocol=https\nhost=forge.example.invalid\nusername=someone\n")]
    [InlineData("protocol=https\n")]
    public async Task Another_address_or_user_gets_no_answer(string description)
    {
        // Arrange
        using var scenario = new GitTokenFileScenario();

        // Act
        var run = await scenario.Ask("get", description);

        // Assert
        run.ShouldSucceedQuietly().Output.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("store")]
    [InlineData("erase")]
    [InlineData("capability")]
    public async Task Any_other_operation_leaves_the_file_alone(string operation)
    {
        // Arrange
        using var scenario = new GitTokenFileScenario();

        // Act
        var run = await scenario.Ask(operation, $"{GitTokenFileScenario.Description}username=example-agent\npassword={GitTokenFileScenario.Token}\n");

        // Assert
        run.ShouldSucceedQuietly().Output.ShouldBeEmpty();
        TokenFile.Read(scenario.File).ShouldBe(GitTokenFileScenario.Token);
    }

    [Fact]
    public async Task A_missing_file_exits_2_and_answers_nothing()
    {
        // Arrange
        using var scenario = new GitTokenFileScenario();
        File.Delete(scenario.File);

        // Act
        var run = await scenario.Ask("get", GitTokenFileScenario.Description);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, $"The token file '{scenario.File}' does not exist.");
        run.Output.ShouldBeEmpty();
    }

    [LinuxFact]
    [SupportedOSPlatform("linux")]
    public async Task A_file_that_another_account_can_read_is_refused_without_its_content()
    {
        // Arrange
        using var scenario = new GitTokenFileScenario();
        File.SetUnixFileMode(scenario.File, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead);

        // Act
        var run = await scenario.Ask("get", GitTokenFileScenario.Description);

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        run.Error.ShouldContain("wider than 0600", StringComparison.Ordinal);
        run.Error.ShouldNotContain(GitTokenFileScenario.Token, StringComparison.Ordinal);
        run.Output.ShouldBeEmpty();
    }

    [LinuxFact]
    [SupportedOSPlatform("linux")]
    public async Task A_link_is_refused()
    {
        // Arrange
        using var scenario = new GitTokenFileScenario();
        var link = Path.Combine(scenario.Root, "link");
        File.CreateSymbolicLink(link, scenario.File);
        scenario.File = link;

        // Act
        var run = await scenario.Ask("get", GitTokenFileScenario.Description);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, $"The token file '{link}' is a link. Name the file itself.");
        run.Output.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("http://forge.example.invalid")]
    [InlineData("https://someone@forge.example.invalid")]
    [InlineData("https://forge.example.invalid/owner")]
    [InlineData("forge.example.invalid")]
    public async Task An_address_that_is_not_a_plain_https_host_is_refused(string address)
    {
        // Arrange
        using var scenario = new GitTokenFileScenario { Address = address };

        // Act
        var run = await scenario.Ask("get", GitTokenFileScenario.Description);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "--address must be an https address without a user, a path, or a query.");
        run.Output.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_relative_file_and_a_user_name_with_a_line_break_are_refused()
    {
        // Arrange
        using var noDirectory = new GitTokenFileScenario { File = "token" };
        using var lineBreak = new GitTokenFileScenario { UserName = "someone\npassword=other" };

        // Act
        var relative = await noDirectory.Ask("get", GitTokenFileScenario.Description);
        var injected = await lineBreak.Ask("get", GitTokenFileScenario.Description);

        // Assert
        relative.ShouldFail(ToolExitCodes.NoResult, "--file must be an absolute path.");
        injected.ShouldFail(ToolExitCodes.NoResult, "--username must not be empty or have a control character.");
    }
}
