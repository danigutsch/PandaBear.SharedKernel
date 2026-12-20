using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Pins the exact refusals, wire messages and passed-through error codes of the appliance session protocol.</summary>
public sealed class ApplianceSessionProtocolTests
{
    private const string Authenticate = """{"op":"authenticate","token":"fixture"}""";

    [Theory]
    [InlineData("truenas", """{"op":"authenticate","token":"fixture"}""")]
    [InlineData("home-assistant", """{"op":"call","method":"sample","params":{}}""")]
    [InlineData("home-assistant", """{"op":"other"}""")]
    [InlineData("truenas", """{"op":"other"}""")]
    [InlineData("truenas", """{"method":"x","params":[]}""")]
    public async Task An_operation_that_is_not_allowed_in_the_current_state_is_refused_without_traffic(string protocol, string request)
    {
        // Arrange
        using var socket = new ScriptedWebSocket();
        var protocolEngine = new ApplianceSessionProtocol(protocol, new ApplianceJsonSocket(socket));
        Func<Task> execute = async () => await protocolEngine.Execute(JsonNode.Parse(request)!.AsObject(), TestContext.Current.CancellationToken);

        // Act
        var failure = await execute.ShouldThrow<InvalidDataException>();

        // Assert
        failure.Message.ShouldBe("Invalid controller operation.");
        socket.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_second_authentication_is_refused_after_a_successful_one()
    {
        // Arrange
        using var socket = new ScriptedWebSocket("""{"type":"auth_required"}""", """{"type":"auth_ok"}""");
        var protocolEngine = new ApplianceSessionProtocol("home-assistant", new ApplianceJsonSocket(socket));
        var first = await protocolEngine.Execute(JsonNode.Parse(Authenticate)!.AsObject(), TestContext.Current.CancellationToken);
        Func<Task> again = async () => await protocolEngine.Execute(JsonNode.Parse(Authenticate)!.AsObject(), TestContext.Current.CancellationToken);

        // Act
        var failure = await again.ShouldThrow<InvalidDataException>();

        // Assert
        first.ToJsonString().ShouldBe("""{"ok":true,"result":null}""");
        failure.Message.ShouldBe("Invalid controller operation.");
        socket.Sent.ShouldBe(["""{"type":"auth","access_token":"fixture"}"""]);
    }

    [Fact]
    public async Task A_failed_authentication_is_reported_and_allows_another_attempt()
    {
        // Arrange
        using var socket = new ScriptedWebSocket("""{"type":"auth_required"}""", """{"type":"auth_invalid"}""", """{"type":"auth_required"}""", """{"type":"auth_ok"}""");
        var protocolEngine = new ApplianceSessionProtocol("home-assistant", new ApplianceJsonSocket(socket));

        var first = await protocolEngine.Execute(JsonNode.Parse(Authenticate)!.AsObject(), TestContext.Current.CancellationToken);

        // Act
        var second = await protocolEngine.Execute(JsonNode.Parse(Authenticate)!.AsObject(), TestContext.Current.CancellationToken);

        // Assert
        first.ToJsonString().ShouldBe("""{"ok":false,"error":"authentication"}""");
        second.ToJsonString().ShouldBe("""{"ok":true,"result":null}""");
    }

    [Fact]
    public async Task An_authentication_without_a_token_is_refused_by_name_before_any_message()
    {
        // Arrange
        using var socket = new ScriptedWebSocket();
        var protocolEngine = new ApplianceSessionProtocol("home-assistant", new ApplianceJsonSocket(socket));
        Func<Task> execute = async () => await protocolEngine.Execute(JsonNode.Parse("""{"op":"authenticate"}""")!.AsObject(), TestContext.Current.CancellationToken);

        // Act
        var failure = await execute.ShouldThrow<InvalidDataException>();

        // Assert
        failure.Message.ShouldBe("Missing authentication input.");
        socket.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_unexpected_greeting_is_refused_by_name_and_the_token_is_never_sent()
    {
        // Arrange
        using var socket = new ScriptedWebSocket("""{"type":"hello"}""");
        var protocolEngine = new ApplianceSessionProtocol("home-assistant", new ApplianceJsonSocket(socket));
        Func<Task> execute = async () => await protocolEngine.Execute(JsonNode.Parse(Authenticate)!.AsObject(), TestContext.Current.CancellationToken);

        // Act
        var failure = await execute.ShouldThrow<InvalidDataException>();

        // Assert
        failure.Message.ShouldBe("Unexpected authentication greeting.");
        socket.Sent.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("truenas", """{"op":"call","params":[]}""", "Missing operation name.")]
    [InlineData("truenas", """{"op":"call","method":"m"}""", "Invalid middleware parameters.")]
    [InlineData("truenas", """{"op":"call","method":"m","params":{}}""", "Invalid middleware parameters.")]
    public async Task A_malformed_middleware_call_is_refused_by_name_and_sends_nothing(string protocol, string request, string message)
    {
        // Arrange
        using var socket = new ScriptedWebSocket();
        var protocolEngine = new ApplianceSessionProtocol(protocol, new ApplianceJsonSocket(socket));
        Func<Task> execute = async () => await protocolEngine.Execute(JsonNode.Parse(request)!.AsObject(), TestContext.Current.CancellationToken);

        // Act
        var failure = await execute.ShouldThrow<InvalidDataException>();

        // Assert
        failure.Message.ShouldBe(message);
        socket.Sent.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("""{"op":"call","method":"m"}""")]
    [InlineData("""{"op":"call","method":"m","params":[]}""")]
    public async Task A_home_assistant_call_needs_object_parameters(string request)
    {
        // Arrange
        using var socket = new ScriptedWebSocket("""{"type":"auth_required"}""", """{"type":"auth_ok"}""");
        var protocolEngine = new ApplianceSessionProtocol("home-assistant", new ApplianceJsonSocket(socket));
        await protocolEngine.Execute(JsonNode.Parse(Authenticate)!.AsObject(), TestContext.Current.CancellationToken);
        Func<Task> execute = async () => await protocolEngine.Execute(JsonNode.Parse(request)!.AsObject(), TestContext.Current.CancellationToken);

        // Act
        var failure = await execute.ShouldThrow<InvalidDataException>();

        // Assert
        failure.Message.ShouldBe("Invalid command parameters.");
        socket.Sent.Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_home_assistant_call_is_framed_with_its_ID_and_type_and_skips_unrelated_messages()
    {
        // Arrange
        using var socket = new ScriptedWebSocket("""{"type":"auth_required"}""", """{"type":"auth_ok"}""", """{"id":1,"type":"event"}""", """{"id":7,"type":"result","success":true}""", """{"id":1,"type":"result","success":true,"result":{"a":1}}""");
        var protocolEngine = new ApplianceSessionProtocol("home-assistant", new ApplianceJsonSocket(socket));
        await protocolEngine.Execute(JsonNode.Parse(Authenticate)!.AsObject(), TestContext.Current.CancellationToken);

        // Act
        var reply = await protocolEngine.Execute(JsonNode.Parse("""{"op":"call","method":"get_config","params":{"k":"v"}}""")!.AsObject(), TestContext.Current.CancellationToken);

        // Assert
        socket.Sent[1].ShouldBe("""{"k":"v","id":1,"type":"get_config"}""");
        reply.ToJsonString().ShouldBe("""{"ok":true,"result":{"a":1}}""");
    }

    [Fact]
    public async Task A_middleware_call_is_framed_with_an_incrementing_ID()
    {
        // Arrange
        using var socket = new ScriptedWebSocket("""{"id":1,"jsonrpc":"2.0","result":1}""", """{"id":2,"jsonrpc":"2.0","result":2}""");
        var protocolEngine = new ApplianceSessionProtocol("truenas", new ApplianceJsonSocket(socket));

        var first = await protocolEngine.Execute(JsonNode.Parse("""{"op":"call","method":"a.b","params":[1]}""")!.AsObject(), TestContext.Current.CancellationToken);

        // Act
        var second = await protocolEngine.Execute(JsonNode.Parse("""{"op":"call","method":"c.d","params":[]}""")!.AsObject(), TestContext.Current.CancellationToken);

        // Assert
        socket.Sent.ShouldBe(["""{"id":1,"jsonrpc":"2.0","method":"a.b","params":[1]}""", """{"id":2,"jsonrpc":"2.0","method":"c.d","params":[]}"""]);
        first.ToJsonString().ShouldBe("""{"ok":true,"result":1}""");
        second.ToJsonString().ShouldBe("""{"ok":true,"result":2}""");
    }

    [Fact]
    public async Task A_middleware_reply_that_is_neither_result_nor_error_is_refused_by_name()
    {
        // Arrange
        using var socket = new ScriptedWebSocket("""{"id":1,"jsonrpc":"2.0"}""");
        var protocolEngine = new ApplianceSessionProtocol("truenas", new ApplianceJsonSocket(socket));
        Func<Task> execute = async () => await protocolEngine.Execute(JsonNode.Parse("""{"op":"call","method":"m","params":[]}""")!.AsObject(), TestContext.Current.CancellationToken);

        // Act
        var failure = await execute.ShouldThrow<InvalidDataException>();

        // Assert
        failure.Message.ShouldBe("Invalid middleware response.");
    }

    [Theory]
    [InlineData("""{"code":7}""", """{"ok":false,"error":"rejected","code":7}""")]
    [InlineData("""{"code":"invalid_info"}""", """{"ok":false,"error":"rejected","code":"invalid_info"}""")]
    [InlineData("""{"code":"invalid_format"}""", """{"ok":false,"error":"rejected","code":"invalid_format"}""")]
    [InlineData("""{"code":"unknown_command"}""", """{"ok":false,"error":"rejected","code":"unknown_command"}""")]
    [InlineData("""{"code":"unauthorized"}""", """{"ok":false,"error":"rejected","code":"unauthorized"}""")]
    [InlineData("""{"code":"not_found"}""", """{"ok":false,"error":"rejected","code":"not_found"}""")]
    [InlineData("""{"code":"not_supported"}""", """{"ok":false,"error":"rejected","code":"not_supported"}""")]
    [InlineData("""{"code":"secret-detail"}""", """{"ok":false,"error":"rejected"}""")]
    [InlineData("""{"message":"secret-detail"}""", """{"ok":false,"error":"rejected"}""")]
    [InlineData("\"secret-detail\"", """{"ok":false,"error":"rejected"}""")]
    public async Task A_refusal_passes_only_a_number_or_a_known_code_through(string error, string expected)
    {
        // Arrange
        using var socket = new ScriptedWebSocket("""{"id":1,"jsonrpc":"2.0","error":""" + error + "}");
        var protocolEngine = new ApplianceSessionProtocol("truenas", new ApplianceJsonSocket(socket));

        // Act
        var reply = await protocolEngine.Execute(JsonNode.Parse("""{"op":"call","method":"m","params":[]}""")!.AsObject(), TestContext.Current.CancellationToken);

        // Assert
        reply.ToJsonString().ShouldBe(expected);
    }

    [Fact]
    public async Task A_home_assistant_failure_without_success_passes_its_numeric_code()
    {
        // Arrange
        using var socket = new ScriptedWebSocket("""{"type":"auth_required"}""", """{"type":"auth_ok"}""", """{"id":1,"type":"result","success":false,"error":{"code":"not_found","message":"secret-detail"}}""");
        var protocolEngine = new ApplianceSessionProtocol("home-assistant", new ApplianceJsonSocket(socket));
        await protocolEngine.Execute(JsonNode.Parse(Authenticate)!.AsObject(), TestContext.Current.CancellationToken);

        // Act
        var reply = await protocolEngine.Execute(JsonNode.Parse("""{"op":"call","method":"m","params":{}}""")!.AsObject(), TestContext.Current.CancellationToken);

        // Assert
        reply.ToJsonString().ShouldBe("""{"ok":false,"error":"rejected","code":"not_found"}""");
    }
}
