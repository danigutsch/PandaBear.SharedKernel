using System.Runtime.Versioning;
using System.Security.Authentication;
using SharedKernel.Workstation.Tests.Unit;

namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>Tests the options, the output, and the exit codes of <c>guest-vm</c>.</summary>
[Trait(TestTraitNames.CapabilityName, "GuestVm")]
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
            _ when run.Arguments.Contains("/usr/bin/test") => new ProcessOutput(1, string.Empty),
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
        harness.Commands.ShouldBe(["/usr/sbin/ip -4 -json route show table all"]);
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
        host.Sent.ShouldBe(GuestTokenScenario.Token);
        host.Harness.Commands.ShouldBeEmpty();
        var client = host.Clients.ShouldHaveSingleItem();
        client.FileName.ShouldEndWith("/ssh", StringComparison.Ordinal);
        client.ArgumentList.ShouldContain("ProxyCommand='/example/workstation' 'guest-vm' 'connect' 'sandboxbr0' %h %p");
        client.ArgumentList[^2].ShouldBe("172.30.5.10");
        client.ArgumentList[^1].ShouldMatch("'/bin/sh' '-c' .* 'sh' '/persist/worker/token' '[0-9a-f]{32}' '13'$");
    }

    [LinuxTheory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task The_token_is_in_no_argument_and_no_message_and_leaves_no_file(int exitCode)
    {
        // Arrange
        using GuestTokenScenario host = new() { Client = (_, _, _) => Task.FromResult(new ProcessOutput(exitCode, string.Empty)) };

        // Act
        var run = await host.Deliver();

        // Assert
        string.Join('\n', host.Clients.ShouldHaveSingleItem().ArgumentList).ShouldNotContain(GuestTokenScenario.Token, StringComparison.Ordinal);
        run.Output.ShouldNotContain(GuestTokenScenario.Token, StringComparison.Ordinal);
        run.Error.ShouldNotContain(GuestTokenScenario.Token, StringComparison.Ordinal);
        host.Leftovers.ShouldBeEmpty();
        host.SentMemory.ToArray().ShouldAllSatisfy(static value => value.ShouldBe((byte)0));
    }

    [LinuxFact]
    public async Task A_canceled_delivery_leaves_no_file_and_no_token_in_the_memory_of_the_transfer()
    {
        // Arrange
        using CancellationTokenSource source = new();
        using GuestTokenScenario host = new()
        {
            Client = async (_, _, cancellationToken) =>
            {
                await source.CancelAsync();
                cancellationToken.ThrowIfCancellationRequested();
                return new ProcessOutput(0, string.Empty);
            },
        };
        Func<Task> deliver = async () => await host.Deliver(source.Token);

        // Act
        await deliver.ShouldThrow<OperationCanceledException>();

        // Assert
        host.Sent.ShouldBe(GuestTokenScenario.Token);
        host.SentMemory.ToArray().ShouldAllSatisfy(static value => value.ShouldBe((byte)0));
        host.Leftovers.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task The_guest_replaces_the_file_with_one_that_only_its_account_can_read()
    {
        // Arrange
        using TemporaryDirectory guest = new();
        var file = Path.Join(guest.Path, "token");
        await File.WriteAllTextAsync(file, "the previous token", TestContext.Current.CancellationToken);
        using GuestTokenScenario host = new("token.guestFile", $"\"{file}\"") { Client = GuestTokenScenario.RunHere };

        // Act
        var run = await host.Deliver();
        var content = await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken);

        // Assert
        run.ShouldSucceedQuietly();
        content.ShouldBe(GuestTokenScenario.Token);
        File.GetUnixFileMode(file).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite);
        Directory.GetFileSystemEntries(guest.Path).ShouldBe([file]);
    }

    [LinuxFact]
    public async Task The_guest_keeps_the_previous_token_when_a_part_of_the_new_one_arrives()
    {
        // Arrange
        using TemporaryDirectory guest = new();
        var file = Path.Join(guest.Path, "token");
        await File.WriteAllTextAsync(file, "the previous token", TestContext.Current.CancellationToken);
        using GuestTokenScenario host = new("token.guestFile", $"\"{file}\"")
        {
            Client = static async (startInfo, input, cancellationToken) => await GuestTokenScenario.RunHere(startInfo, input[..^1], cancellationToken),
        };

        // Act
        var run = await host.Deliver();
        var content = await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken);

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "The guest did not take the token: only a part of the token arrived");
        content.ShouldBe("the previous token");
        Directory.GetFileSystemEntries(guest.Path).ShouldBe([file]);
    }

    [LinuxTheory]
    [InlineData(1, "refused\u001b[2J", ToolExitCodes.NoResult, "The guest did not take the token: refused\\u001B[2J")]
    [InlineData(255, "Host key verification failed.\n", ToolExitCodes.NoResult, "The guest did not take the token: Host key verification failed.")]
    [InlineData(255, "worker@172.30.5.10: Permission denied (publickey).\n", ToolExitCodes.NoResult, "The guest did not take the token: worker@172.30.5.10: Permission denied (publickey).")]
    [InlineData(255, "Connection closed\n", 75, "The guest did not answer over SSH: Connection closed")]
    public async Task A_failure_of_the_ssh_client_exits_75_only_when_a_later_run_may_pass(int client, string error, int exitCode, string message)
    {
        // Arrange
        using GuestTokenScenario host = new() { Client = (_, _, _) => Task.FromResult(new ProcessOutput(client, string.Empty, error)) };

        // Act
        var run = await host.Deliver();

        // Assert
        run.ShouldFail(exitCode, message);
    }

    [LinuxFact]
    public async Task No_token_is_created_while_the_host_key_is_unknown()
    {
        // Arrange
        using GuestTokenScenario host = new();
        host.Remove("known_hosts");

        // Act
        var run = await host.Deliver();

        // Assert
        run.ShouldFail(
            ToolExitCodes.NoResult,
            "~/.config/sandbox-vm/known_hosts does not exist, so the SSH host key of the guest is unknown. No token was sent. Run workstation guest-vm apply to record it.");
        host.Requests.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("", "The bridge sandboxbr0 does not exist or has no IPv4 address. No token was sent.")]
    [InlineData("172.30.5.1/24 172.30.6.1/24", "The bridge sandboxbr0 has more than one IPv4 address. No token was sent.")]
    [InlineData("172.30.6.1/24", "~/.config/sandbox-vm/known_hosts has no host key for 172.30.6.10. No token was sent. Run workstation guest-vm apply to record it.")]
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
    public async Task A_connection_that_the_host_does_not_allow_exits_2_before_a_token_exists()
    {
        // Arrange
        using GuestTokenScenario host = new();
        host.Harness.ProbeGuest = static () => throw new InvalidOperationException("Cannot bind a connection.");

        // Act
        var run = await host.Deliver();

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "Cannot bind a connection.");
        host.Requests.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("two lines", "must have exactly one line, with an ed25519 key for 172.30.5.10. No token was sent.")]
    [InlineData("malformed", "must have exactly one line, with an ed25519 key for 172.30.5.10. No token was sent.")]
    [InlineData("no identity", "~/.config/sandbox-vm/ssh_ed25519 does not exist. No token was sent.")]
    [InlineData("shared identity", "~/.config/sandbox-vm/ssh_ed25519 must be a file of yours that only you can read and write.")]
    [InlineData("no ssh", "requires an installed OpenSSH client")]
    public async Task No_token_is_created_while_the_way_to_the_guest_has_a_fault(string fault, string message)
    {
        // Arrange
        using GuestTokenScenario host = new();
        switch (fault)
        {
            case "two lines":
                host.WritePrivate("known_hosts", $"172.30.5.10 ssh-ed25519 {SshKeys.Ed25519(1)}\n172.30.5.10 ssh-ed25519 {SshKeys.Ed25519(2)}\n");
                break;
            case "malformed":
                host.WritePrivate("known_hosts", "172.30.5.10 ssh-ed25519 AAAA\n");
                break;
            case "no identity":
                host.Remove("ssh_ed25519");
                break;
            case "shared identity":
                File.SetUnixFileMode(host.PathOf("ssh_ed25519"), UnixFileMode.UserRead | UnixFileMode.GroupRead);
                break;
            case "no ssh":
                File.Delete(Path.Join(host.Harness.Root, "usr/bin/ssh"));
                break;
        }

        // Act
        var run = await host.Deliver();

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        run.Error.ShouldContain(message, StringComparison.Ordinal);
        host.Requests.ShouldBeEmpty();
        host.Clients.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_tool_path_that_a_shell_could_read_in_another_way_is_refused_before_a_token_exists()
    {
        // Arrange
        using GuestTokenScenario host = new();
        host.Harness.Self = ["/example/work\\station"];

        // Act
        var run = await host.Deliver();

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "The command line of this tool cannot be the proxy command of SSH. No token was sent. Install the tool at a path without control characters and backslashes.");
        host.Requests.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task Credentials_in_a_directory_that_lets_the_group_in_are_not_read()
    {
        // Arrange
        using GuestTokenScenario host = new();
        var directory = Path.GetDirectoryName(host.PathOf("github-app.pem"))!;
        File.SetUnixFileMode(directory, File.GetUnixFileMode(directory) | UnixFileMode.GroupRead);

        // Act
        var run = await host.Deliver();

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.NoResult);
        run.Error.ShouldContain("is refused: it has mode 0740, which lets group or others in", StringComparison.Ordinal);
        host.Requests.ShouldBeEmpty();
        host.Clients.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("github-app.pem", "open")]
    [InlineData("github-app.json", "open")]
    [InlineData("github-app.pem", "link")]
    [InlineData("github-app.json", "directory")]
    public async Task Credentials_that_are_no_file_of_only_the_account_are_not_read(string name, string fault)
    {
        // Arrange
        using GuestTokenScenario host = new();
        var file = host.PathOf(name);
        switch (fault)
        {
            case "open":
                File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead);
                break;
            case "link":
                File.Move(file, file + ".real");
                File.CreateSymbolicLink(file, file + ".real");
                break;
            case "directory":
                File.Delete(file);
                Directory.CreateDirectory(file);
                break;
        }

        // Act
        var run = await host.Deliver();

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, $"{name} in the directory of the credentials must be a file of yours, no link, that only you can read. No token was created.");
        host.Requests.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("""{ "token": "ghs_synthetic", "repository_selection": "selected", "repositories": [{ "name": "example-repo" }] }""")]
    [InlineData("""{ "token": "ghs_synthetic", "permissions": { "contents": "write", "metadata": "read" }, "repositories": [{ "name": "example-repo" }] }""")]
    [InlineData("""{ "token": "ghs_synthetic", "permissions": { "contents": "write", "metadata": "read" }, "repository_selection": "all", "repositories": [{ "name": "example-repo" }] }""")]
    [InlineData("""{ "token": "ghs_synthetic", "permissions": { "contents": "admin", "metadata": "read" }, "repository_selection": "selected", "repositories": [{ "name": "example-repo" }] }""")]
    [InlineData("""{ "token": "ghs_synthetic", "permissions": { "contents": "write", "metadata": "write" }, "repository_selection": "selected", "repositories": [{ "name": "example-repo" }] }""")]
    [InlineData("""{ "token": "ghs_synthetic", "permissions": { "contents": "write", "secrets": "read" }, "repository_selection": "selected", "repositories": [{ "name": "example-repo" }] }""")]
    [InlineData("""{ "token": "ghs_synthetic", "permissions": { "contents": "write" }, "repository_selection": "selected", "repositories": [{ "name": "other" }] }""")]
    [InlineData("""{ "token": "ghs_synthetic", "permissions": { "contents": "read" }, "repository_selection": "selected" }""")]
    [InlineData("""{ "token": "ghs_synthetic", "permissions": { "contents": "read" }, "repository_selection": "selected", "repositories": [] }""")]
    public async Task A_token_that_can_do_more_than_requested_is_not_delivered(string answer)
    {
        // Arrange
        using GuestTokenScenario host = new() { GitHubAnswer = answer };

        // Act
        var run = await host.Deliver();

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "GitHub returned a token that is not limited to the declared repositories and permissions. It was not sent.");
        host.Clients.ShouldBeEmpty();
    }

    [LinuxTheory]
    [InlineData("""{ "token": "ghs_synthetic", "permissions": { "contents": "write", "metadata": "read" }, "repository_selection": "selected", "repositories": [{ "name": "Example-Repo" }] }""")]
    public async Task A_token_that_can_do_no_more_than_requested_is_delivered(string answer)
    {
        // Arrange
        using GuestTokenScenario host = new() { GitHubAnswer = answer };

        // Act
        var run = await host.Deliver();

        // Assert
        run.ShouldSucceedQuietly();
        host.Sent.ShouldBe(GuestTokenScenario.Token);
    }

    [LinuxFact]
    public async Task A_certificate_of_github_that_is_not_accepted_exits_2()
    {
        // Arrange
        using GuestTokenScenario host = new() { GitHubFailure = new HttpRequestException("tls", new AuthenticationException("The certificate is not valid.")) };

        // Act
        var run = await host.Deliver();

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "The TLS connection to GitHub failed: The certificate is not valid.");
    }

    [LinuxFact]
    public async Task An_answer_of_github_above_the_limit_exits_2()
    {
        // Arrange
        using GuestTokenScenario host = new() { GitHubAnswer = new string(' ', (1024 * 1024) + 1) };

        // Act
        var run = await host.Deliver();

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "GitHub answered with more than 1 MiB. No token was sent.");
    }

    [LinuxFact]
    public async Task An_apply_runs_every_program_of_root_with_limits()
    {
        // Arrange
        using WorkstationHarness harness = new($"\"guestVm\": {GuestSettings.With(string.Empty, null)}", static run => new ProcessOutput(run.Arguments.Contains("/usr/sbin/lvs") ? 5 : 0, "[]"));
        harness.UnlimitedRunner = ScriptedProcessRunner.Answering(static run => throw new InvalidOperationException($"{run.FileName} ran without a limit."));
        harness.WriteGuestHost();

        // Act
        var run = await harness.Run("guest-vm", "apply", "--allow-elevation");

        // Assert
        run.Error.ShouldNotContain("ran without a limit", StringComparison.Ordinal);
        harness.Commands.ShouldContain(static command => command.Contains("/usr/sbin/lvs", StringComparison.Ordinal));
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
    public async Task Connect_exits_2_when_the_device_does_not_lead_to_the_guest()
    {
        // Arrange
        using WorkstationHarness harness = new(string.Empty) { Input = string.Empty };

        // Act
        var run = await harness.Run("guest-vm", "connect", "no-such-device", "127.0.0.1", "9");

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "The address 127.0.0.1 is not in the one IPv4 network that the device no-such-device must have.");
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
