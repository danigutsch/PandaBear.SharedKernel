using System.Net.WebSockets;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Exercises the persistent native protocols, controller framing and trust boundaries.</summary>
public sealed class ApplianceSessionTests
{
    [Theory]
    [InlineData("ws://localhost/api/current", "30")]
    [InlineData("wss://localhost/api/current", "0")]
    [InlineData("wss://localhost/api/current", "3601")]
    public async Task Refuses_invalid_timeout_and_unverified_middleware_urls_before_opening_a_session(string endpoint, string timeout)
    {
        // Arrange
        using var errors = new InvariantStringWriter();
        var parsed = InventoryCommandLine.Create().Parse(["websocket-session", "truenas", "--endpoint", endpoint, "--timeout", timeout]);

        // Act
        var exit = await parsed.InvokeAsync(new System.CommandLine.InvocationConfiguration { Error = errors, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);

        // Assert
        exit.ShouldBe(2);
        errors.ToString().ShouldContain("timeout", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("invalid_info", "invalid_info")]
    [InlineData("unrecognized-secret-text", null)]
    public async Task Reports_only_recognized_native_refusal_codes(string code, string? expected)
    {
        // Act
        var replies = await ApplianceSessionFixture.Run("truenas", ["""{"op":"call","method":"sample","params":[]}"""], async (ws, ct) =>
        {
            _ = await new ApplianceJsonSocket(ws).Receive(ct);
            await ApplianceSessionFixture.Send(ws, $$"""{"id":1,"jsonrpc":"2.0","error":{"code":"{{code}}","message":"untrusted"} }""", ct);
        });
        var reply = replies[^1];
        var reported = (string?)reply["code"];

        // Assert
        reported.ShouldBe(expected);
        reply.ContainsKey("message").ShouldBeFalse();
    }

    [Fact]
    public async Task Reports_a_numeric_middleware_error_without_its_request_or_message()
    {
        // Act
        var replies = await ApplianceSessionFixture.Run("truenas", ["""{"op":"call","method":"read","params":[]}"""], async (ws, ct) =>
        {
            _ = await new ApplianceJsonSocket(ws).Receive(ct);
            await ApplianceSessionFixture.Send(ws, """{"id":1,"jsonrpc":"2.0","error":{"code":-32602,"data":"untrusted"}}""", ct);
        });

        // Assert
        replies[^1]["code"]!.GetValue<int>().ShouldBe(-32602);
        replies[^1].Count.ShouldBe(3);
    }

    [Theory]
    [InlineData("home-assistant", "ws://localhost/api/websocket", true)]
    [InlineData("home-assistant", "wss://localhost/prefix/api/websocket", true)]
    [InlineData("home-assistant", "http://localhost/api/websocket", false)]
    [InlineData("truenas", "wss://localhost/api/current", true)]
    [InlineData("truenas", "ws://localhost/api/current", false)]
    [InlineData("truenas", "wss://localhost/wrong", false)]
    [InlineData("truenas", "wss://user@localhost/api/current", false)]
    [InlineData("truenas", "wss://localhost/api/current?q=1", false)]
    [InlineData("truenas", "wss://localhost/api/current#section", false)]
    [InlineData("other", "wss://localhost/api/current", false)]
    public void Supports_the_native_application_path_without_embedded_secrets(string protocol, string endpoint, bool permitted)
    {
        // Act, Assert
        ApplianceSessionCommandLine.TryEndpoint(protocol, endpoint, out _).ShouldBe(permitted);
    }

    [Fact]
    public async Task Correlates_home_assistant_commands_after_authentication_and_fragmented_events()
    {
        // Act
        var replies = await ApplianceSessionFixture.Run("home-assistant", ["""{"op":"authenticate","token":"fixture"}""", """{"op":"call","method":"sample","params":{"id":500}}""", """{"op":"call","method":"retry","params":{}}""", """{"op":"close"}"""], async (ws, ct) =>
        {
            await ApplianceSessionFixture.Send(ws, """{"type":"auth_required"}""", ct);
            var peer = new ApplianceJsonSocket(ws);
            (await peer.Receive(ct))["access_token"]!.GetValue<string>().ShouldBe("fixture");
            await ApplianceSessionFixture.Send(ws, """{"type":"auth_ok"}""", ct);
            (await peer.Receive(ct))["id"]!.GetValue<int>().ShouldBe(1);
            await ApplianceSessionFixture.Send(ws, """{"id":"1","type":"result","success":true}""", ct);
            await ApplianceSessionFixture.Send(ws, """{"id":1,"type":"event"}""", ct);
            await ApplianceSessionFixture.Send(ws, """{"id":1,"type":"result","success":false,"error":"fixture-private"}""", ct);
            (await peer.Receive(ct))["id"]!.GetValue<int>().ShouldBe(2);
            await ApplianceSessionFixture.Send(ws, """{"id":2,"type":"result","success":true,"result":"é"}""", ct);
        });

        // Assert
        replies.Select(x => x["ok"]!.GetValue<bool>()).ToArray().ShouldBe([true, true, false, true]);
        replies[2]["error"]!.GetValue<string>().ShouldBe("rejected");
        replies[3]["result"]!.GetValue<string>().ShouldBe("é");
    }

    [Theory]
    [InlineData("{\"type\":\"unknown\"}", "transport")]
    [InlineData("{\"type\":\"auth_required\"}", "authentication")]
    public async Task Rejects_invalid_greetings_or_credentials(string hello, string error)
    {
        // Act
        var replies = await ApplianceSessionFixture.Run("home-assistant", ["""{"op":"authenticate","token":"fixture"}"""], async (ws, ct) =>
        {
            await ApplianceSessionFixture.Send(ws, hello, ct);
            if (hello.Contains("auth_required", StringComparison.Ordinal))
            {
                _ = await new ApplianceJsonSocket(ws).Receive(ct);
                await ApplianceSessionFixture.Send(ws, """{"type":"auth_invalid","message":"never echo"}""", ct);
            }
        });

        // Assert
        replies[^1]["error"]!.GetValue<string>().ShouldBe(error);
    }

    [Theory]
    [InlineData("{\"id\":1,\"jsonrpc\":\"2.0\",\"result\":null}", true, null)]
    [InlineData("{\"id\":1,\"jsonrpc\":\"2.0\",\"error\":{}}", false, "rejected")]
    [InlineData("{\"id\":1,\"jsonrpc\":\"2.0\"}", false, "transport")]
    [InlineData("{\"id\":1,\"jsonrpc\":\"1.0\",\"result\":null}", false, "transport")]
    [InlineData("{\"id\":1,\"id\":1}", false, "transport")]
    [InlineData("[]", false, "transport")]
    public async Task Correlates_middleware_calls_and_rejects_malformed_results(string response, bool success, string? error)
    {
        // Act
        var replies = await ApplianceSessionFixture.Run("truenas", ["""{"op":"call","method":"system.version","params":[]}"""], async (ws, ct) =>
        {
            var request = await new ApplianceJsonSocket(ws).Receive(ct);
            request["method"]!.GetValue<string>().ShouldBe("system.version");
            request["params"]!.AsArray().Count.ShouldBe(0);
            await ApplianceSessionFixture.Send(ws, """{"id":2,"jsonrpc":"2.0","result":"wrong"}""", ct);
            await ApplianceSessionFixture.Send(ws, response, ct);
        });

        // Assert
        replies[^1]["ok"]!.GetValue<bool>().ShouldBe(success);
        var observedError = (string?)replies[^1]["error"];
        observedError.ShouldBe(error);
    }

    [Theory]
    [InlineData("home-assistant", "{\"op\":\"call\",\"method\":\"get_config\",\"params\":{}}")]
    [InlineData("home-assistant", "{\"op\":\"authenticate\"}")]
    [InlineData("truenas", "{\"op\":\"authenticate\"}")]
    [InlineData("truenas", "{\"op\":\"call\",\"params\":[]}")]
    [InlineData("truenas", "{\"op\":\"call\",\"method\":\"read\",\"params\":{}}")]
    public async Task Refuses_invalid_controller_requests(string protocol, string command)
    {
        // Act
        var replies = await ApplianceSessionFixture.Run(protocol, [command], (_, _) => Task.CompletedTask);

        // Assert
        replies[^1]["error"]!.GetValue<string>().ShouldBe("transport");
    }

    [Fact]
    public async Task Rejects_binary_replies()
    {
        // Act
        var replies = await ApplianceSessionFixture.Run("truenas", ["""{"op":"call","method":"read","params":[]}"""], async (ws, ct) =>
        {
            _ = await new ApplianceJsonSocket(ws).Receive(ct);
            await ws.SendAsync("{}"u8.ToArray().AsMemory(), WebSocketMessageType.Binary, true, ct);
        });

        // Assert
        replies[^1]["error"]!.GetValue<string>().ShouldBe("transport");
    }

    [Fact]
    public async Task Refuses_an_oversized_controller_reply_without_writing_a_frame_prefix()
    {
        // Arrange
        using var output = new MemoryStream();
        var payload = new System.Text.Json.Nodes.JsonObject { ["result"] = new string('x', ApplianceControllerPipe.MaximumBytes) };

        // Act
        Func<Task> write = async () => await ApplianceControllerPipe.Write(output, payload, TestContext.Current.CancellationToken);

        // Assert
        await write.ShouldThrow<InvalidDataException>();
        output.Length.ShouldBe(0L);
    }

    [Theory]
    [InlineData("00000000", typeof(InvalidDataException))]
    [InlineData("01000001", typeof(InvalidDataException))]
    [InlineData("0000", typeof(EndOfStreamException))]
    [InlineData("000000027B", typeof(EndOfStreamException))]
    public async Task Rejects_invalid_local_frame_lengths(string hex, Type expected)
    {
        // Arrange
        using var stream = new MemoryStream(Convert.FromHexString(hex));

        // Act
        var error = await Record.ExceptionAsync(async () => await ApplianceControllerPipe.Read(stream, TestContext.Current.CancellationToken));

        // Assert
        error!.GetType().ShouldBe(expected);
    }

}
