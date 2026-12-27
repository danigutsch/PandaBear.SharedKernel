using System.Runtime.Versioning;
using SharedKernel.Workstation.Tests.Unit;

namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>Tests the options, the output, and the exit codes of <c>guest-vm</c>.</summary>
[Trait(TestTraitNames.CapabilityName, "WorkstationCommands")]
[SupportedOSPlatform("linux")]
public sealed class GuestVmCommandTests
{
    private const string Forget = "/usr/bin/sudo -k";

    [LinuxFact]
    public async Task A_plan_never_asks_for_a_password_and_forgets_the_credentials_also_when_it_is_blocked()
    {
        // Arrange
        using WorkstationHarness harness = new($"\"guestVm\": {GuestSettings.With(string.Empty, null)}", static run =>
            run.FileName == "/usr/sbin/ip" ? new ProcessOutput(0, "[]") : new ProcessOutput(run.Arguments is ["-k"] ? 0 : 5, string.Empty, "no group\u001b[2J"));
        harness.WriteGuestHost();

        // Act
        var run = await harness.Run("guest-vm", "plan", "--allow-elevation");

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        run.Error.ShouldStartWith("volume: The list of the volume group vg0 failed with exit code 5. no group\\u001B[2J\n", StringComparison.Ordinal);
        harness.Commands.Where(static command => command.StartsWith("/usr/bin/sudo", StringComparison.Ordinal) && command != Forget)
            .ShouldAllSatisfy(static command => command.ShouldStartWith("/usr/bin/sudo -n -- /usr/bin/env -i ", StringComparison.Ordinal));
        harness.Commands[^1].ShouldBe(Forget);
    }

    [LinuxFact]
    public async Task A_failed_apply_exits_1_and_forgets_the_credentials()
    {
        // Arrange
        using WorkstationHarness harness = new($"\"guestVm\": {GuestSettings.With(string.Empty, null)}", static run => run switch
        {
            { FileName: "/usr/sbin/ip" } => new ProcessOutput(0, "[]"),
            _ when run.Arguments.Contains("/usr/sbin/lvcreate") => new ProcessOutput(5, string.Empty, "no space"),
            _ => new ProcessOutput(0, string.Empty),
        });
        harness.WriteGuestHost();

        // Act
        var run = await harness.Run("guest-vm", "apply", "--allow-elevation");

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed);
        run.Error.ShouldContain("The creation of vg0/sandbox failed with exit code 5. no space", StringComparison.Ordinal);
        harness.Commands[^1].ShouldBe(Forget);
    }

    [LinuxFact]
    public async Task A_plan_without_allow_elevation_stops_at_the_first_read_of_root()
    {
        // Arrange
        using WorkstationHarness harness = new($"\"guestVm\": {GuestSettings.With(string.Empty, null)}", static _ => new ProcessOutput(0, "[]"));
        harness.WriteGuestHost();

        // Act
        var run = await harness.Run("guest-vm", "plan");

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        run.Error.ShouldContain("--allow-elevation", StringComparison.Ordinal);
        harness.Commands.ShouldBe(["/usr/sbin/ip -4 -json route"]);
    }

    [LinuxFact]
    public async Task A_token_reaches_the_guest_for_only_the_declared_repositories()
    {
        // Arrange
        using GuestTokenScenario host = new();

        // Act
        var run = await host.Deliver();

        // Assert
        run.ShouldSucceedQuietly();
        run.Output.ShouldBe("guest-vm: delivered a token for example-repo\n");
        host.Requests.ShouldBe(["""{"repositories":["example-repo"],"permissions":{"contents":"write","metadata":"read"}}"""]);
        host.Copied.ShouldBe((GuestTokenScenario.Token, UnixFileMode.UserRead | UnixFileMode.UserWrite));
        host.Harness.Commands.Length.ShouldBe(2);
        host.Harness.Commands[0].ShouldContain("ProxyCommand='/example/workstation' 'guest-vm' 'connect' 'sandboxbr0' %h %p", StringComparison.Ordinal);
        host.Harness.Commands[0].ShouldMatch("172\\.30\\.5\\.10.*:/persist/worker/token\\.[0-9a-f]{32}$");
        host.Harness.Commands[1].ShouldMatch("'/usr/bin/mv' '--force' '--no-target-directory' '--' '/persist/worker/token\\.[0-9a-f]{32}' '/persist/worker/token'$");
    }

    [LinuxTheory]
    [InlineData(null)]
    [InlineData("/usr/bin/mv")]
    public async Task The_token_is_in_no_argument_and_no_message_and_leaves_no_file(string? failing)
    {
        // Arrange
        using GuestTokenScenario host = new() { Failing = failing };

        // Act
        var run = await host.Deliver();

        // Assert
        host.Copied.ShouldNotBeNull();
        string.Join('\n', host.Harness.Commands).ShouldNotContain(GuestTokenScenario.Token, StringComparison.Ordinal);
        run.Output.ShouldNotContain(GuestTokenScenario.Token, StringComparison.Ordinal);
        run.Error.ShouldNotContain(GuestTokenScenario.Token, StringComparison.Ordinal);
        host.Leftovers.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_token_that_cannot_be_put_in_place_is_removed_from_the_guest()
    {
        // Arrange
        using GuestTokenScenario host = new() { Failing = "/usr/bin/mv" };

        // Act
        var run = await host.Deliver();

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "Cannot replace the token in the guest: refused\\u001B[2J");
        host.Harness.Commands[^1].ShouldMatch("'/usr/bin/rm' '-f' '--' '/persist/worker/token\\.[0-9a-f]{32}'$");
    }

    [LinuxFact]
    public async Task No_token_is_created_while_the_host_key_is_unknown()
    {
        // Arrange
        using GuestTokenScenario host = new();
        host.RemoveRecord();

        // Act
        var run = await host.Deliver();

        // Assert
        run.ShouldFail(
            ToolExitCodes.NoResult,
            "~/.secrets/sandbox-vm/known_hosts does not exist, so the SSH host key of the guest is unknown. No token was sent. Run workstation guest-vm apply to record it.");
        host.Requests.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("", "The bridge sandboxbr0 does not exist or has no IPv4 address. No token was sent.")]
    [InlineData("172.30.5.1/24 172.30.6.1/24", "The bridge sandboxbr0 has more than one IPv4 address. No token was sent.")]
    [InlineData("172.30.6.1/24", "~/.secrets/sandbox-vm/known_hosts has no host key for 172.30.6.10. No token was sent. Run workstation guest-vm apply to record it.")]
    public async Task The_guest_address_comes_only_from_the_one_address_of_the_bridge(string addresses, string message)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(addresses);
        using GuestTokenScenario host = new() { Addresses = addresses.Split(' ', StringSplitOptions.RemoveEmptyEntries) };

        // Act
        var run = await host.Deliver();

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, message);
        host.Requests.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_guest_that_does_not_answer_exits_75_before_a_token_exists()
    {
        // Arrange
        using GuestTokenScenario host = new();
        host.Harness.ProbeGuest = static () => throw new IOException("Cannot reach the guest.");

        // Act
        var run = await host.Deliver();

        // Assert
        run.ShouldFail(75, "Cannot reach the guest. No token was sent.");
        host.Requests.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_github_that_does_not_answer_exits_75()
    {
        // Arrange
        using GuestTokenScenario host = new() { GitHubFailure = new HttpRequestException("no route") };

        // Act
        var run = await host.Deliver();

        // Assert
        run.ExitCode.ShouldBe(75);
        host.Harness.Commands.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("sandbox.example.org", "22")]
    [InlineData("172.30.5.10", "ssh")]
    public async Task Connect_takes_only_an_ipv4_address_and_a_port(string address, string port)
    {
        // Arrange
        using WorkstationHarness harness = new(string.Empty) { Input = string.Empty };

        // Act
        var run = await harness.Run("guest-vm", "connect", "sandboxbr0", address, port);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "connect takes the name of a network device, an IPv4 address such as 172.30.5.10, and a port from 1 to 65535.");
    }

    [LinuxFact]
    public async Task Connect_exits_1_when_the_device_does_not_lead_to_the_guest()
    {
        // Arrange
        using WorkstationHarness harness = new(string.Empty) { Input = string.Empty };

        // Act
        var run = await harness.Run("guest-vm", "connect", "no-such-device", "127.0.0.1", "9");

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed);
        run.Error.ShouldStartWith("Cannot reach 127.0.0.1:9 through no-such-device: ", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/usr/share/dotnet/dotnet", "/usr/share/dotnet/dotnet /tool/SharedKernel.Workstation.Tool.dll")]
    [InlineData("/tool/workstation", "/tool/workstation")]
    public void The_tool_starts_itself_again_also_as_a_local_tool(string process, string expected)
    {
        // Act
        var command = ToolHost.SelfCommand(process, "/tool");

        // Assert
        string.Join(' ', command).Replace('\\', '/').ShouldBe(expected);
    }
}
