using System.Net.Sockets;
using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests which guests a connection accepts, and how its relay ends.</summary>
[Trait(TestTraitNames.CapabilityName, "Engine")]
[SupportedOSPlatform("linux")]
public sealed class GuestConnectionTests
{
    [Theory]
    [InlineData("sandboxbr0", "sandbox.example.org", "22")]
    [InlineData("sandboxbr0", "172.30.5", "22")]
    [InlineData("sandboxbr0", "172.30.05.10", "22")]
    [InlineData("sandboxbr0", "172.30.5.10/24", "22")]
    [InlineData("sandboxbr0", "::1", "22")]
    [InlineData("sandboxbr0", "172.30.5.10", "0")]
    [InlineData("sandboxbr0", "172.30.5.10", "65536")]
    [InlineData("sandboxbr0", "172.30.5.10", "ssh")]
    [InlineData("sandboxbr0", "172.30.5.10", "+22")]
    [InlineData("a-name-that-is-too-long", "172.30.5.10", "22")]
    [InlineData("-x", "172.30.5.10", "22")]
    [InlineData("", "172.30.5.10", "22")]
    [InlineData(null, null, null)]
    public void Anything_but_a_device_an_ipv4_address_and_a_port_is_refused(string? device, string? address, string? port)
    {
        // Act
        var connection = GuestConnection.Parse(device, address, port);

        // Assert
        connection.ShouldBeNull();
    }

    [LinuxFact]
    public async Task The_relay_carries_both_directions_and_ends_with_the_far_side()
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;
        using RelayScenario scenario = new();
        await scenario.SendInput("ping"u8.ToArray(), token);

        // Act
        var relay = scenario.Copy(TimeSpan.FromMinutes(1), token);
        using var guest = await scenario.Accept(token);
        var received = await RelayScenario.ReadToEnd(guest, token);
        await guest.SendAsync("pong"u8.ToArray(), token);
        guest.Shutdown(SocketShutdown.Send);
        await relay;

        // Assert
        received.ShouldBe("ping"u8.ToArray());
        scenario.Output.ShouldBe("pong"u8.ToArray());
    }

    [LinuxFact]
    public async Task The_relay_ends_with_the_far_side_while_the_input_stays_open()
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;
        using RelayScenario scenario = new();

        // Act
        var relay = scenario.Copy(TimeSpan.FromMinutes(1), token);
        using (var guest = await scenario.Accept(token))
        {
            guest.Shutdown(SocketShutdown.Both);
        }

        await relay;

        // Assert
        scenario.Output.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task The_relay_does_not_wait_forever_for_a_silent_far_side_after_the_input_ended()
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;
        using RelayScenario scenario = new();
        await scenario.SendInput([], token);

        // Act
        var relay = scenario.Copy(TimeSpan.FromMilliseconds(20), token);
        using var guest = await scenario.Accept(token);
        await relay;

        // Assert
        scenario.Output.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_connection_through_a_device_that_does_not_lead_to_the_guest_reaches_nothing()
    {
        // Arrange
        using RelayScenario scenario = new();
        Func<Task> relay = async () => await scenario.Relay("sandboxbr0", TestContext.Current.CancellationToken);

        // Act
        var exception = await relay.ShouldThrow<IOException>();

        // Assert
        exception.Message.ShouldStartWith("Cannot reach 127.0.0.1:", StringComparison.Ordinal);
        scenario.IsReached.ShouldBeFalse();
    }
}
