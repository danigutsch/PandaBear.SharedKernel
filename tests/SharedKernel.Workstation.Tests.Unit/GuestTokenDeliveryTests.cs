using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests what a delivery needs before it sends a token, where it sends it, and how it reports a failure.</summary>
[Trait(TestTraitNames.CapabilityName, "GuestVm")]
[SupportedOSPlatform("linux")]
public sealed class GuestTokenDeliveryTests
{
    [LinuxFact]
    public async Task The_token_reaches_the_guest_only_on_standard_input_and_leaves_the_memory()
    {
        // Arrange
        using GuestDeliveryScenario host = new();

        // Act
        await host.Deliver();

        // Assert
        var client = host.Clients.ShouldHaveSingleItem();
        client.FileName.ShouldEndWith("/usr/bin/ssh", StringComparison.Ordinal);
        client.ArgumentList.ShouldContain("ProxyCommand='/example/workstation' 'guest-vm' 'connect' 'sandboxbr0' %h %p");
        client.ArgumentList.ShouldContain("User=worker");
        client.ArgumentList.ShouldContain("172.30.5.10");
        client.ArgumentList[^1].ShouldContain("/persist/worker/token", StringComparison.Ordinal);
        string.Join(' ', client.ArgumentList).ShouldNotContain(GuestDeliveryScenario.Token, StringComparison.Ordinal);
        host.Sent.ShouldBe(GuestDeliveryScenario.Token);
        host.SentMemory.ToArray().ShouldAllSatisfy(static value => value.ShouldBe((byte)0));
    }

    [LinuxFact]
    public async Task A_check_probes_the_guest_through_the_bridge_and_sends_nothing()
    {
        // Arrange
        using GuestDeliveryScenario host = new();

        // Act
        await host.Check();

        // Assert
        host.Probes.ShouldHaveSingleItem().ShouldBe("sandboxbr0 172.30.5.10 22");
        host.Clients.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task The_delivery_names_the_limits_of_the_token_and_the_directory_of_the_login()
    {
        // Arrange
        using GuestDeliveryScenario host = new();

        // Act
        var delivery = await host.Create();

        // Assert
        delivery.Repositories.ShouldHaveSingleItem().ShouldBe("example-repo");
        delivery.Permissions.Count.ShouldBe(2);
        delivery.Permissions["contents"].ShouldBe("write");
        delivery.Permissions["metadata"].ShouldBe("read");
        delivery.AccessDirectory.ShouldBe(host.Access);
    }

    [LinuxFact]
    public async Task Another_port_and_another_network_decide_where_the_token_goes()
    {
        // Arrange
        using GuestDeliveryScenario host = new("guest.sshPort", "2222") { Addresses = ["172.30.6.1/24"] };
        host.Record("[172.30.6.10]:2222");

        // Act
        await host.Deliver();

        // Assert
        host.Probes.ShouldHaveSingleItem().ShouldBe("sandboxbr0 172.30.6.10 2222");
        var client = host.Clients.ShouldHaveSingleItem();
        client.ArgumentList.ShouldContain("Port=2222");
        client.ArgumentList.ShouldContain("172.30.6.10");
    }

    [LinuxFact]
    public async Task A_guest_on_another_port_does_not_use_the_key_of_the_default_port()
    {
        // Arrange
        using GuestDeliveryScenario host = new("guest.sshPort", "2222");
        Func<Task> deliver = host.Deliver;

        // Act
        var exception = await deliver.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe("~/.config/sandbox-vm/known_hosts has no host key for 172.30.5.10. No token was sent. Run workstation guest-vm apply to record it.");
        host.Clients.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("", "The bridge sandboxbr0 does not exist or has no IPv4 address. No token was sent.")]
    [InlineData("172.30.5.1/24 172.30.6.1/24", "The bridge sandboxbr0 has more than one IPv4 address. No token was sent.")]
    [InlineData("172.30.6.1/24", "~/.config/sandbox-vm/known_hosts has no host key for 172.30.6.10. No token was sent. Run workstation guest-vm apply to record it.")]
    public async Task A_bridge_that_does_not_lead_to_the_recorded_guest_gets_no_token(string addresses, string problem)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(addresses);
        using GuestDeliveryScenario host = new() { Addresses = addresses.Split(' ', StringSplitOptions.RemoveEmptyEntries) };
        Func<Task> deliver = host.Deliver;

        // Act
        var exception = await deliver.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe(problem);
        host.Probes.ShouldBeEmpty();
        host.Clients.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("known_hosts", "~/.config/sandbox-vm/known_hosts does not exist, so the SSH host key of the guest is unknown. No token was sent. Run workstation guest-vm apply to record it.")]
    [InlineData("ssh_ed25519", "~/.config/sandbox-vm/ssh_ed25519 does not exist. No token was sent.")]
    public async Task A_missing_file_of_the_login_stops_the_check(string name, string problem)
    {
        // Arrange
        using GuestDeliveryScenario host = new();
        host.Remove(name);
        Func<Task> check = host.Check;

        // Act
        var exception = await check.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe(problem);
        host.Probes.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("172.30.5.10 ssh-ed25519 not-a-key\n")]
    [InlineData("172.30.5.10 ssh-rsa AAAA\n")]
    [InlineData("172.30.5.10 \n172.30.5.10 \n")]
    public async Task A_record_that_is_not_one_ed25519_key_stops_the_check(string record)
    {
        // Arrange
        using GuestDeliveryScenario host = new();
        host.Write("known_hosts", record);
        Func<Task> check = host.Check;

        // Act
        var exception = await check.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe(
            "~/.config/sandbox-vm/known_hosts must have exactly one line, with an ed25519 key for 172.30.5.10. No token was sent. Run workstation guest-vm apply to record it.");
        host.Probes.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_record_that_is_removed_during_the_delivery_sends_no_token()
    {
        // Arrange
        using GuestDeliveryScenario host = new();
        host.BeforeAddress = () => host.Remove("known_hosts");
        Func<Task> deliver = host.Deliver;

        // Act
        var exception = await deliver.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe("No token was sent. The SSH host pin could not be read or staged.");
        host.Clients.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_host_without_an_ssh_client_does_not_reach_for_the_guest()
    {
        // Arrange
        using GuestDeliveryScenario host = new();
        host.RemoveClient();
        Func<Task> check = host.Check;

        // Act
        var exception = await check.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe("The controller requires an installed OpenSSH client.");
        host.Probes.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("workstation")]
    [InlineData("/example/work\\station")]
    [InlineData("/example/work\nstation")]
    public async Task A_path_of_this_tool_that_a_shell_could_read_differently_is_refused(string program)
    {
        // Arrange
        using GuestDeliveryScenario host = new() { Connect = [program] };
        Func<Task> check = host.Check;

        // Act
        var exception = await check.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe(
            "The command line of this tool cannot be the proxy command of SSH. No token was sent. Install the tool at a path without control characters and backslashes.");
        host.Probes.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_guest_that_accepts_no_connection_can_get_the_token_later()
    {
        // Arrange
        using GuestDeliveryScenario host = new() { Probe = static () => throw new IOException("Cannot reach the guest.") };
        Func<Task> deliver = host.Deliver;

        // Act
        var exception = await deliver.ShouldThrow<TimeoutException>();

        // Assert
        exception.Message.ShouldBe("Cannot reach the guest. No token was sent.");
        host.Clients.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_connection_that_the_host_does_not_allow_is_a_permanent_failure()
    {
        // Arrange
        using GuestDeliveryScenario host = new() { Probe = static () => throw new InvalidOperationException("Not allowed.") };
        Func<Task> deliver = host.Deliver;

        // Act
        var exception = await deliver.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe("Not allowed.");
        host.Clients.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_session_that_does_not_start_can_pass_later()
    {
        // Arrange
        using GuestDeliveryScenario host = new() { Answer = static () => Task.FromResult(new ProcessOutput(255, string.Empty, "Connection closed")) };
        Func<Task> deliver = host.Deliver;

        // Act
        var exception = await deliver.ShouldThrow<TimeoutException>();

        // Assert
        exception.Message.ShouldStartWith("The guest did not answer over SSH: ", StringComparison.Ordinal);
        exception.Message.ShouldContain("Connection closed", StringComparison.Ordinal);
        host.SentMemory.ToArray().ShouldAllSatisfy(static value => value.ShouldBe((byte)0));
    }

    [LinuxTheory]
    [InlineData(255, "Host key verification failed.")]
    [InlineData(255, "worker: Permission denied (publickey).")]
    [InlineData(1, "only a part of the token arrived")]
    public async Task A_guest_that_refuses_the_token_is_a_permanent_failure(int exitCode, string error)
    {
        // Arrange
        using GuestDeliveryScenario host = new() { Answer = () => Task.FromResult(new ProcessOutput(exitCode, string.Empty, error)) };
        Func<Task> deliver = host.Deliver;

        // Act
        var exception = await deliver.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldStartWith("The guest did not take the token: ", StringComparison.Ordinal);
        exception.Message.ShouldContain(error, StringComparison.Ordinal);
        exception.Message.ShouldNotContain(GuestDeliveryScenario.Token, StringComparison.Ordinal);
        host.SentMemory.ToArray().ShouldAllSatisfy(static value => value.ShouldBe((byte)0));
    }

    [LinuxFact]
    public async Task A_connection_that_breaks_while_the_token_is_sent_can_pass_later()
    {
        // Arrange
        using GuestDeliveryScenario host = new() { Answer = static () => throw new IOException("Broken pipe") };
        Func<Task> deliver = host.Deliver;

        // Act
        var exception = await deliver.ShouldThrow<TimeoutException>();

        // Assert
        exception.Message.ShouldBe("The connection to the guest ended before the token was sent.");
        host.SentMemory.ToArray().ShouldAllSatisfy(static value => value.ShouldBe((byte)0));
    }

    [LinuxFact]
    public async Task An_empty_token_is_not_sent()
    {
        // Arrange
        using GuestDeliveryScenario host = new();
        Func<Task> deliver = async () => await host.Deliver(" ");

        // Act
        var exception = await deliver.ShouldThrow<ArgumentException>();

        // Assert
        exception.ParamName.ShouldBe("token");
        host.Probes.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_guest_without_a_token_section_has_no_delivery()
    {
        // Arrange
        using GuestDeliveryScenario host = new("token", null);
        Func<Task> create = host.Create;

        // Act
        var exception = await create.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("guestVm.token", StringComparison.Ordinal);
    }
}
