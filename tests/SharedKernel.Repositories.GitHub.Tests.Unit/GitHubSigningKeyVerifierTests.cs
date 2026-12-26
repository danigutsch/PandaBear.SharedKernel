using System.Net;
using System.Text.Json;
using SharedKernel.Processes;

namespace SharedKernel.Repositories.GitHub.Tests.Unit;

/// <summary>Tests the comparison of a public key with the signing keys that GitHub lists.</summary>
public sealed class GitHubSigningKeyVerifierTests
{
    [Fact]
    public async Task A_listed_key_is_found_whatever_its_comment()
    {
        // Arrange
        using var check = new SigningKeyCheck();
        check.Answer("""[{"id":1,"key":"ssh-ed25519 AAAAOther"},{"id":2,"key":"ssh-ed25519 AAAAAgentKey laptop","title":"agents"}]""");

        // Act
        var run = await check.Run();

        // Assert
        run.ShouldSucceedQuietly();
        run.Output.ShouldBe(
            "GitHub lists the signing key for octo-agent. A commit shows as verified only when its committer address is also a verified address of that account.\n");
        var request = check.Handler.Requests.ShouldHaveSingleItem();
        request.Message.RequestUri.ShouldBe(new Uri("https://api.github.com/users/octo-agent/ssh_signing_keys?per_page=100&page=1"));
    }

    [Theory]
    [InlineData("\nssh-ed25519 AAAAAgentKey agent@example.invalid")]
    [InlineData("ssh-ed25519 AAAAAgentKey agent@example.invalid\r\n\r\n")]
    public async Task Empty_lines_around_the_key_do_not_count(string content)
    {
        // Arrange
        using var check = new SigningKeyCheck(content);
        check.Answer("""[{"key":"ssh-ed25519 AAAAAgentKey"}]""");

        // Act
        var run = await check.Run();

        // Assert
        run.ShouldSucceedQuietly();
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("""[{"id":1,"key":"ssh-ed25519 AAAAOther","title":"x"}]""")]
    [InlineData("""[{"id":1,"key":"ssh-rsa AAAAAgentKey","title":"x"}]""")]
    public async Task A_key_that_is_not_in_a_complete_list_is_reported(string answer)
    {
        // Arrange
        using var check = new SigningKeyCheck();
        check.Answer(answer);

        // Act
        var run = await check.Run();

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed, run.Error);
        run.Output.ShouldContain("does not list", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_key_on_a_later_page_is_found()
    {
        // Arrange
        using var check = new SigningKeyCheck();
        check.Answer(JsonSerializer.Serialize(Enumerable.Range(0, 100).Select(static id => new Dictionary<string, string> { ["key"] = "ssh-ed25519 AAAA" + id })));
        check.Answer("""[{"key":"ssh-ed25519 AAAAAgentKey"}]""");

        // Act
        var run = await check.Run();

        // Assert
        run.ShouldSucceedQuietly();
        check.Handler.Requests.Count.ShouldBe(2);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("""{"message":"Not Found"}""")]
    [InlineData("""[{"id":1}]""")]
    [InlineData("""[{"key":1}]""")]
    [InlineData("""[{"key":"ssh-ed25519"}]""")]
    [InlineData("[1,2]")]
    public async Task An_answer_that_is_no_list_of_keys_gives_no_result(string answer)
    {
        // Arrange
        using var check = new SigningKeyCheck();
        check.Answer(answer);

        // Act
        var run = await check.Run();

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "GitHub returned an invalid list of signing keys.");
    }

    [Fact]
    public async Task A_refused_request_gives_no_result()
    {
        // Arrange
        using var check = new SigningKeyCheck();
        check.Handler.EnqueueJson(HttpStatusCode.Forbidden, """{"message":"\u001b[31mlimit"}""");

        // Act
        var run = await check.Run();

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "HTTP 403");
        run.Error.ShouldNotContain("limit", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("garbage")]
    [InlineData("ssh-ed25519")]
    [InlineData("ssh-ed25519 AAAAAgentKey first\nssh-ed25519 AAAAOther second\n")]
    [InlineData("ssh-ed25519\nAAAAAgentKey\n")]
    [InlineData("-----BEGIN OPENSSH PRIVATE KEY----- secret-marker")]
    public async Task A_file_that_is_no_public_key_is_refused_without_its_content_or_a_request(string content)
    {
        // Arrange
        using var check = new SigningKeyCheck(content);

        // Act
        var run = await check.Run();

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "not one OpenSSH public key");
        run.Error.ShouldNotContain("secret-marker", StringComparison.Ordinal);
        check.Handler.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("")]
    [InlineData("-a")]
    [InlineData("a/../b")]
    [InlineData("a b")]
    [InlineData("a?x=1")]
    [InlineData("a\n")]
    public async Task Only_a_plain_account_name_reaches_the_address(string account)
    {
        // Arrange
        using var check = new SigningKeyCheck();

        // Act
        var run = await check.Run(account);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "GitHub account");
        check.Handler.Requests.ShouldBeEmpty();
    }
}
