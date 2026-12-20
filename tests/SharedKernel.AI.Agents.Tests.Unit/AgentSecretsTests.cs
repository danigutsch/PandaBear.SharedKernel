using System.Globalization;
using System.Text;
using Microsoft.Extensions.AI;

namespace SharedKernel.AI.Agents.Tests.Unit;

/// <summary>Checks that secrets and very long text do not reach the record of a session.</summary>
public sealed class AgentSecretsTests
{
    // Put together here, so that no scanner takes this file for a leak.
    private const string Token = "ghp_" + "1B4rT7kP0qL9sV2xC5mN8zD3fG6hJ1wYe2Ux";

    private static readonly string PrivateKey = "-----BEGIN RSA " + "PRIVATE KEY-----\n" + string.Concat(Enumerable.Repeat("MIIEowIBAAKCAQEA1c7yqjKJ0vYxT3mQ9uZ8nB5dL2rW6pHsVfXgEoCkNtRaUiMh\n", 4)) + "-----END RSA " + "PRIVATE KEY-----";

    [Fact]
    public async Task A_secret_is_removed_from_every_step_but_not_from_the_work()
    {
        // Arrange
        var session = new TestSession { Echo = static text => $"token: {text}!" };
        session.Assignment = session.Assignment with { Prompt = $"Use {Token} now." };
        session.Model
            .Answers(new TextReasoningContent($"The token is {Token}."), new TextContent($"I use {Token}."), TestSession.Call("1", Token))
            .Does(static _ => throw new HttpRequestException($"Refused {Token}."));
        Func<Task> run = async () => await session.Run();

        // Act
        await run.ShouldThrow<HttpRequestException>();

        // Assert
        session.Model.LastResults.ShouldBe([$"token: {Token}!"]);
        session.Log.Entries.ShouldAllSatisfy(static entry => entry.Text.ShouldNotContain(Token[4..], StringComparison.Ordinal));
        session.Log.Entries[1].Text.ShouldStartWith("Use [removed: ", StringComparison.Ordinal);
        session.Log.Entries[1].Text.ShouldEndWith("] now.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_key_with_several_lines_is_removed_from_the_arguments_of_a_tool()
    {
        // Arrange
        var session = new TestSession();
        session.Model.Answers(TestSession.Call("1", $"before\n{PrivateKey}\nafter")).Answers(new TextContent("Done."));

        // Act
        await session.Run();

        // Assert
        session.Log.Entries.ShouldAllSatisfy(static entry => entry.Text.ShouldNotContain("MIIEowIBAAKCAQEA", StringComparison.Ordinal));
        var call = session.Log.Of(AgentEventKind.ToolCall).ShouldHaveSingleItem();
        call.Text.ShouldContain("before", StringComparison.Ordinal);
        call.Text.ShouldContain("after", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\\n")]
    [InlineData("\\r\\n")]
    public async Task A_key_with_escaped_line_breaks_is_removed(string lineBreak)
    {
        // Arrange
        var session = new TestSession { Echo = _ => $"{{\"key\": \"{PrivateKey.Replace("\n", lineBreak, StringComparison.Ordinal)}\", \"name\": \"app\"}}" };
        session.Model.Answers(TestSession.Call("1")).Answers(new TextContent("Done."));

        // Act
        await session.Run();

        // Assert
        session.Log.Of(AgentEventKind.ToolResult).ShouldHaveSingleItem().Text.ShouldBe("""{"key": "[removed: private-key]", "name": "app"}""");
    }

    [Fact]
    public async Task A_key_that_the_agent_reads_is_removed_with_its_line_numbers()
    {
        // Arrange
        using var files = new TestFiles().Add("key.pem", $"before\n{PrivateKey}\nafter\n");
        var session = new TestSession();
        session.Assignment = session.Assignment with { Tools = AgentTools.ForReading(files.Workspace) };
        session.Model
            .Answers(ScriptedModel.Call("1", "read_file", new() { ["path"] = "key.pem" }), ScriptedModel.Call("2", "read_file", new() { ["path"] = "key.pem", ["count"] = 4 }))
            .Answers(new TextContent("Done."));

        // Act
        await session.Run();

        // Assert
        session.Log.Of(AgentEventKind.ToolResult).Select(static entry => entry.Text)
            .ShouldBe(["1\tbefore\n2\t[removed: private-key]\n8\tafter", "1\tbefore\n2\t[removed: private-key]\n(The file has 8 lines. Read on from line 5.)"]);
    }

    [Theory]
    [InlineData("var password = ReadPassword(prompt);")]
    [InlineData("public string Token { get; init; } = string.Empty;")]
    [InlineData("if (text.StartsWith(\"-----BEGIN " + "PRIVATE KEY-----\")) { return Parse(text); }")]
    [InlineData("commit 9fceb02d0ae598e95dc970b74767f19372d61af8")]
    [InlineData("Version=\"11.0.101\" id: 7f3c1d1e-6f0b-4f0e-9a51-2c8a0d1b7e11")]
    public async Task Ordinary_code_is_kept_as_it_is(string code)
    {
        // Arrange
        var session = new TestSession();
        session.Model.Answers(new TextContent(code));

        // Act
        await session.Run();

        // Assert
        session.Log.Of(AgentEventKind.Answer).ShouldHaveSingleItem().Text.ShouldBe(code);
    }

    [Fact]
    public async Task Long_text_keeps_its_start_and_its_end()
    {
        // Arrange
        var session = new TestSession { Echo = static _ => "start" + new string('x', 50_000) + "end" };
        session.Model.Answers(TestSession.Call("1")).Answers(new TextContent("Done."));

        // Act
        await session.Run();

        // Assert
        var text = session.Log.Of(AgentEventKind.ToolResult).ShouldHaveSingleItem().Text;
        text.Length.ShouldBeLessThan(20_100);
        text.ShouldStartWith("startxxx", StringComparison.Ordinal);
        text.ShouldContain("\n(30008 characters left out)\n", StringComparison.Ordinal);
        text.ShouldEndWith("xxxend", StringComparison.Ordinal);
        session.Model.LastResults.ShouldHaveSingleItem().ShouldNotBeNull().Length.ShouldBe(50_008);
    }

    [Theory]
    [InlineData("a\n{0}")]
    [InlineData("a\r\n\t{0}\n")]
    [InlineData("{{\"text\": \"a\\n{0}\"}}")]
    [InlineData("C:\\new\\{0}")]
    public async Task A_secret_after_an_escaped_character_is_removed_from_arguments(string format)
    {
        // Arrange
        var session = new TestSession();
        session.Model.Answers(TestSession.Call("1", string.Format(CultureInfo.InvariantCulture, format, Token))).Answers(new TextContent("Done."));

        // Act
        await session.Run();

        // Assert
        session.Log.Entries.ShouldAllSatisfy(static entry => entry.Text.ShouldNotContain(Token[4..], StringComparison.Ordinal));
        session.Log.Of(AgentEventKind.ToolCall).ShouldHaveSingleItem().Text.ShouldContain("[removed: ", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_secret_is_removed_from_names_and_identifiers()
    {
        // Arrange
        var session = new TestSession();
        session.Model
            .Does(static _ => Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, [ScriptedModel.Call(Token, Token)])) { ModelId = Token }))
            .Answers(new TextContent("Done."));

        // Act
        await session.Run();

        // Assert
        session.Log.Entries.ShouldAllSatisfy(static entry => $"{entry.Text} {entry.Tool} {entry.CallId} {entry.Model}".ShouldNotContain(Token[4..], StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_rest_of_a_key_is_removed_when_its_first_line_is_missing()
    {
        // Arrange
        using var files = new TestFiles().Add("key.pem", $"before\n{PrivateKey.Replace("-----END", "c2hvcnQ=\n-----END", StringComparison.Ordinal)}\nafter\n");
        var session = new TestSession();
        session.Assignment = session.Assignment with { Tools = AgentTools.ForReading(files.Workspace) };
        session.Model.Answers(ScriptedModel.Call("1", "read_file", new() { ["path"] = "key.pem", ["start"] = 3 })).Answers(new TextContent("Done."));

        // Act
        await session.Run();

        // Assert
        session.Log.Of(AgentEventKind.ToolResult).ShouldHaveSingleItem().Text.ShouldBe("3\t[removed: private-key]\n9\tafter");
    }

    [Fact]
    public async Task Many_marks_of_keys_do_not_end_the_session()
    {
        // Arrange
        var session = new TestSession { Echo = static _ => string.Concat(Enumerable.Repeat("-----BEGIN " + "PRIVATE KEY-----\n", 20_000)) + string.Concat(Enumerable.Repeat("-----END A\n", 20_000)) };
        session.Model.Answers(TestSession.Call("1")).Answers(new TextContent("Done."));

        // Act
        var result = await session.Run();

        // Assert
        result.Outcome.ShouldBe(AgentOutcome.Completed);
    }

    [Fact]
    public async Task Text_is_never_cut_inside_of_a_character()
    {
        // Arrange
        var session = new TestSession { Echo = static _ => "x" + string.Concat(Enumerable.Repeat("\U0001F600", 20_000)) + "x" };
        session.Model.Answers(TestSession.Call("1")).Answers(new TextContent("Done."));

        // Act
        await session.Run();

        // Assert
        var text = session.Log.Of(AgentEventKind.ToolResult).ShouldHaveSingleItem().Text;
        text.EnumerateRunes().ShouldNotContain(Rune.ReplacementChar);
        text.ShouldContain("\n(20004 characters left out)\n", StringComparison.Ordinal);
    }
}
