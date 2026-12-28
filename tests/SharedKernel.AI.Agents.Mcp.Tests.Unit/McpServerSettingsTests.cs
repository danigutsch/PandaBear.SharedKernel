namespace SharedKernel.AI.Agents.Mcp.Tests.Unit;

/// <summary>Guards how a host can reach a server.</summary>
public sealed class McpServerSettingsTests
{
    [Fact]
    public void A_server_is_reached_by_a_command_or_by_a_secure_address()
    {
        // Arrange
        var local = new McpServerSettings("docs-1") { Command = ["podman", "run", "--network=none", "docs"] };
        var remote = new McpServerSettings("a23456789012345678901234") { Address = new Uri("https://mcp.example.com/mcp"), Authorization = "Bearer abc" };

        // Act
        var problems = new[] { local.Problem(), remote.Problem() };

        // Assert
        problems.ShouldBe([null, null]);
        local.TimeLimit.ShouldBe(TimeSpan.FromSeconds(60));
        local.Environment.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("", "The name of a server has lower-case letters, digits and -, and at most 24 characters.")]
    [InlineData("Docs", "The name of a server has lower-case letters, digits and -, and at most 24 characters.")]
    [InlineData("my_docs", "The name of a server has lower-case letters, digits and -, and at most 24 characters.")]
    [InlineData("a234567890123456789012345", "The name of a server has lower-case letters, digits and -, and at most 24 characters.")]
    public void A_name_that_could_not_start_a_tool_name_is_the_problem(string name, string expected)
    {
        // Arrange
        var settings = new McpServerSettings(name) { Command = ["docs"] };

        // Act
        var problem = settings.Problem();

        // Assert
        problem.ShouldBe(expected);
    }

    [Theory]
    [InlineData(false, null, "A server has either a command or an address.")]
    [InlineData(true, "https://mcp.example.com/", "A server has either a command or an address.")]
    [InlineData(false, "http://mcp.example.com/", "The address of a server starts with https:// and has no user name or password.")]
    [InlineData(false, "https://user:pass@mcp.example.com/", "The address of a server starts with https:// and has no user name or password.")]
    [InlineData(false, "/mcp", "The address of a server starts with https:// and has no user name or password.")]
    public void A_server_without_one_clear_way_to_reach_it_is_the_problem(bool hasCommand, string? address, string expected)
    {
        // Arrange
        var settings = new McpServerSettings("docs") { Command = hasCommand ? ["docs"] : [], Address = address is null ? null : new Uri(address, UriKind.RelativeOrAbsolute) };

        // Act
        var problem = settings.Problem();

        // Assert
        problem.ShouldBe(expected);
    }

    [Fact]
    public void A_credential_for_a_command_and_a_time_limit_of_zero_are_problems()
    {
        // Arrange
        var credential = new McpServerSettings("docs") { Command = ["docs"], Authorization = "Bearer abc" };
        var time = new McpServerSettings("docs") { Command = ["docs"], TimeLimit = TimeSpan.Zero };
        var shortest = new McpServerSettings("docs") { Command = ["docs"], TimeLimit = TimeSpan.FromTicks(1) };

        // Act
        var problems = new[] { credential.Problem(), time.Problem(), shortest.Problem() };

        // Assert
        problems.ShouldBe(["Only a server with an address gets an Authorization header.", "The time limit is above zero.", null]);
    }

    [Fact]
    public void The_text_of_the_settings_has_no_credential_and_no_query()
    {
        // Arrange
        var remote = new McpServerSettings("docs") { Address = new Uri("https://mcp.example.com/mcp?key=abc"), Authorization = "Bearer secret-value" };
        var local = new McpServerSettings("files") { Command = ["podman", "run", "-e", "TOKEN=secret-value"] };

        // Act
        var texts = new[] { remote.ToString(), local.ToString() };

        // Assert
        texts.ShouldBe(["docs (https://mcp.example.com/mcp)", "files (command podman)"]);
    }

    [Fact]
    public async Task Settings_with_a_problem_open_no_connection()
    {
        // Arrange
        var settings = new McpServerSettings("Docs") { Command = ["docs"] };

        // Act
        Func<Task> open = async () => await McpConnection.Open(settings, TestContext.Current.CancellationToken);

        // Assert
        var exception = await open.ShouldThrow<ArgumentException>();
        exception.Message.ShouldContain("The name of a server has lower-case letters", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_command_that_does_not_exist_is_a_connection_problem_without_text_of_the_server()
    {
        // Arrange
        var settings = new McpServerSettings("docs") { Command = ["/nonexistent/mcp-server-for-a-test"], TimeLimit = TimeSpan.FromSeconds(5) };

        // Act
        Func<Task> open = async () => await McpConnection.Open(settings, TestContext.Current.CancellationToken);

        // Assert
        var exception = await open.ShouldThrow<McpConnectionException>();
        exception.Message.ShouldContain("The server docs (command /nonexistent/mcp-server-for-a-test) did not start or did not answer as a Model Context Protocol server", StringComparison.Ordinal);
    }
}
