using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using SharedKernel.Sandbox.Containers;

namespace SharedKernel.AI.Agents.Mcp.Tests.Unit;

/// <summary>Checks how settings become a transport, how an answer becomes text, and what a server that cannot start looks like.</summary>
public sealed class McpWireTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("Bearer token-for-the-test")]
    public void A_server_with_an_address_is_reached_over_HTTP_under_its_name(string? authorization)
    {
        // Arrange
        var settings = new McpServerSettings("docs") { Address = new Uri("https://mcp.example.test/mcp"), Authorization = authorization };

        // Act
        var transport = McpWire.TransportTo(settings);

        // Assert
        transport.ShouldBeOfType<HttpClientTransport>();
        transport.Name.ShouldBe("docs");
    }

    [Fact]
    public void A_server_with_a_command_is_reached_through_its_standard_streams_under_its_name()
    {
        // Arrange
        var settings = new McpServerSettings("files")
        {
            Command = ["mcp-server", "--root", "/work"],
            Environment = new Dictionary<string, string>(StringComparer.Ordinal) { ["MODE"] = "read" },
        };

        // Act
        var transport = McpWire.TransportTo(settings);
        var process = McpWire.ProcessOf(settings, null);

        // Assert
        transport.ShouldBeOfType<StdioClientTransport>();
        transport.Name.ShouldBe("files");
        process.Command.ShouldBe("mcp-server");
        process.Arguments.ShouldNotBeNull().ToArray().ShouldBe(["--root", "/work"]);
        process.InheritEnvironmentVariables.ShouldBeFalse();
        process.EnvironmentVariables.ShouldNotBeNull().ToArray().ShouldBe([new KeyValuePair<string, string?>("MODE", "read")]);
    }

    [Fact]
    public void A_server_in_a_container_is_reached_through_the_standard_streams_of_its_container()
    {
        // Arrange
        var container = new McpContainer("localhost/docs:1") { Command = ["serve"] };
        var settings = new McpServerSettings("docs") { Container = container };

        // Act
        var transport = McpWire.TransportTo(settings);
        var process = McpWire.ProcessOf(settings, null);

        // Assert
        transport.ShouldBeOfType<StdioClientTransport>();
        transport.Name.ShouldBe("docs");
        process.Command.ShouldBe("podman");
        process.Arguments.ShouldNotBeNull().ToArray().ShouldBe([.. container.Arguments(null)]);
        process.InheritEnvironmentVariables.ShouldBeFalse();
    }

    [Fact]
    public void The_program_that_starts_a_container_finds_its_helpers_and_its_storage_and_gets_nothing_else_of_this_process()
    {
        // Arrange
        var settings = new McpServerSettings("docs") { Container = new McpContainer("localhost/docs:1") };
        var here = Environment.GetEnvironmentVariables().Keys.Cast<string>().ToHashSet(StringComparer.Ordinal);
        string[] needed = ["HOME", "PATH", "XDG_RUNTIME_DIR"];

        // Act
        var variables = McpWire.ProcessOf(settings, null).EnvironmentVariables.ShouldNotBeNull();

        // Assert
        foreach (var name in needed.Where(here.Contains))
        {
            variables[name].ShouldBe(Environment.GetEnvironmentVariable(name));
        }

        variables["CONTAINERS_CONF"].ShouldBe("/dev/null");
        variables.Keys.Except(PodmanEnvironment.Kept, StringComparer.Ordinal).ToArray().ShouldBe(["CONTAINERS_CONF"]);
        variables.Keys.ShouldContain("PATH");
    }

    [Fact]
    public void Content_that_is_not_text_is_left_out_and_named()
    {
        // Arrange
        var result = new CallToolResult
        {
            Content = [new TextContentBlock { Text = "A picture:" }, new ImageContentBlock { Data = "AAAA"u8.ToArray(), MimeType = "image/png" }],
        };

        // Act
        var text = McpWire.TextOf(result);

        // Assert
        text.ShouldBe("A picture:\n[Content of the type image is left out.]");
    }

    [Fact]
    public void An_answer_without_content_has_no_text()
    {
        // Act
        var text = McpWire.TextOf(new CallToolResult { Content = [] });

        // Assert
        text.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_command_that_does_not_exist_is_a_connection_problem_without_text_of_the_system()
    {
        // Arrange
        var settings = new McpServerSettings("files") { Command = [$"no-such-command-{Guid.NewGuid():N}"], TimeLimit = TimeSpan.FromSeconds(5) };

        // Act
        Func<Task> open = async () =>
        {
            var connection = await McpConnection.Open(settings, TestContext.Current.CancellationToken);
            await connection.DisposeAsync();
        };

        // Assert
        var exception = await open.ShouldThrow<McpConnectionException>();
        exception.Message.ShouldStartWith("The server files (command no-such-command-", StringComparison.Ordinal);
        exception.Message.ShouldContain("did not start or did not answer as a Model Context Protocol server", StringComparison.Ordinal);
        exception.InnerException.ShouldNotBeNull();
    }

    [Fact]
    public async Task Settings_with_a_problem_are_refused_before_anything_starts()
    {
        // Arrange
        var settings = new McpServerSettings("files");

        // Act
        Func<Task> open = async () =>
        {
            var connection = await McpConnection.Open(settings, TestContext.Current.CancellationToken);
            await connection.DisposeAsync();
        };

        // Assert
        var exception = await open.ShouldThrow<ArgumentException>();
        exception.ParamName.ShouldBe("settings");
    }

    [Fact]
    public void A_connection_problem_can_be_made_with_and_without_a_message()
    {
        // Act
        var plain = new McpConnectionException();
        var told = new McpConnectionException("The server is gone.");

        // Assert
        plain.InnerException.ShouldBeNull();
        told.Message.ShouldBe("The server is gone.");
    }
}
