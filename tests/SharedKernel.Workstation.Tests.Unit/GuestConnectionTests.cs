using System.Net.Sockets;
using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests which guests a connection accepts, and how its relay ends.</summary>
[Trait(TestTraitNames.CapabilityName, "GuestVm")]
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
    [InlineData("sandboxbr0", "172.30.5.10", "022")]
    [InlineData("sandboxbr0", "172.30.5.10", "00")]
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
        Func<Task> open = async () => await scenario.Open("no-such-device", ["127.0.0.1/8"], TestContext.Current.CancellationToken);

        // Act
        var exception = await open.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldStartWith("Cannot bind a connection to the device no-such-device: ", StringComparison.Ordinal);
        exception.Message.ShouldEndWith(" An account without rights needs Linux 5.7 or later for it.", StringComparison.Ordinal);
        scenario.IsReached.ShouldBeFalse();
    }

    [LinuxTheory]
    [InlineData("")]
    [InlineData("172.30.6.1/24")]
    [InlineData("127.0.0.1/8 172.30.6.1/24")]
    [InlineData("127.0.0.2/32")]
    public async Task An_address_outside_the_one_network_of_the_device_is_refused(string addresses)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(addresses);
        using RelayScenario scenario = new();
        Func<Task> open = async () => await scenario.Open(
            "lo", addresses.Split(' ', StringSplitOptions.RemoveEmptyEntries), TestContext.Current.CancellationToken);

        // Act
        var exception = await open.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe("The address 127.0.0.1 is not in the one IPv4 network that the device lo must have.");
        scenario.IsReached.ShouldBeFalse();
    }

    [LinuxFact]
    public async Task A_relay_through_a_device_that_the_host_does_not_have_reaches_nothing()
    {
        // Arrange
        using MemoryStream input = new([1]);
        using MemoryStream output = new();
        var connection = GuestConnection.Parse("no-such-device", "172.30.5.10", "22").ShouldNotBeNull();
        Func<Task> relay = async () => await connection.Relay(input, output, TestContext.Current.CancellationToken);

        // Act
        var exception = await relay.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe("The address 172.30.5.10 is not in the one IPv4 network that the device no-such-device must have.");
        input.Position.ShouldBe(0);
        output.Length.ShouldBe(0);
    }

    [LinuxFact]
    public async Task A_canceled_connection_is_not_reported_as_a_guest_that_does_not_answer()
    {
        // Arrange
        using RelayScenario scenario = new();
        using CancellationTokenSource canceled = new();
        await canceled.CancelAsync();
        Func<Task> open = async () => await scenario.Open("lo", ["127.0.0.1/8"], canceled.Token);

        // Act
        var exception = await open.ShouldThrowAssignableTo<OperationCanceledException>();

        // Assert
        exception.ShouldNotBeNull();
        scenario.IsReached.ShouldBeFalse();
    }

    [Theory]
    [InlineData(SocketError.TimedOut)]
    [InlineData(SocketError.ConnectionRefused)]
    [InlineData(SocketError.HostUnreachable)]
    public void A_guest_that_does_not_answer_can_answer_later(SocketError error)
    {
        // Act
        var failure = RelayScenario.Failure(new SocketException((int)error));

        // Assert
        failure.ShouldBeOfType<IOException>().Message.ShouldStartWith("Cannot reach 172.30.5.10:22 through sandboxbr0: ", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(SocketError.AccessDenied)]
    [InlineData(SocketError.NetworkUnreachable)]
    [InlineData(SocketError.AddressNotAvailable)]
    public void Any_other_failure_of_a_connection_is_permanent(SocketError error)
    {
        // Act
        var failure = RelayScenario.Failure(new SocketException((int)error));

        // Assert
        failure.ShouldBeOfType<InvalidOperationException>().Message.ShouldStartWith("Cannot reach 172.30.5.10:22 through sandboxbr0: ", StringComparison.Ordinal);
    }
}
