using System.Runtime.Versioning;
using System.Globalization;
using System.Net;
using System.Net.Sockets;

namespace SharedKernel.Sandbox.Containers.Tests.Integration;

/// <summary>Checks what a command in a real container can do, and what it cannot.</summary>
public sealed class PodmanSandboxTests
{
    [Fact(SkipType = typeof(Podman), SkipUnless = nameof(Podman.IsAvailable), Skip = Podman.MissingReason)]
    public async Task A_command_works_on_the_files_of_its_workspace()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var box = new Box();
        await File.WriteAllTextAsync(Path.Join(box.Workspace, "in.txt"), "hello", ct);

        // Act
        var result = await box.Run(box.Script("pwd; tr a-z A-Z < in.txt > out.txt; echo warn >&2; exit 3"), ct);

        // Assert
        result.ExitCode.ShouldBe(3);
        result.Succeeded.ShouldBeFalse();
        result.Output.ShouldBe(new SandboxText("/workspace\n", false));
        result.Error.ShouldBe(new SandboxText("warn\n", false));
        var written = Path.Join(box.Workspace, "out.txt");
        var text = await File.ReadAllTextAsync(written, ct);
        text.ShouldBe("HELLO");
        File.Delete(written);
    }

    [Fact(SkipType = typeof(Podman), SkipUnless = nameof(Podman.IsAvailable), Skip = Podman.MissingReason)]
    public async Task No_shell_interprets_the_arguments()
    {
        // Arrange
        using var box = new Box();

        // Act
        var result = await box.Run(box.Command("echo", "$HOME; id", "a  b", "--privileged"), TestContext.Current.CancellationToken);

        // Assert
        result.Output.Text.ShouldBe("$HOME; id a  b --privileged\n");
    }

    [Fact(SkipType = typeof(Podman), SkipUnless = nameof(Podman.IsAvailable), Skip = Podman.MissingReason)]
    public async Task A_program_that_does_not_exist_is_a_failed_command()
    {
        // Arrange
        using var box = new Box();

        // Act
        var result = await box.Run(box.Command("--privileged") with { Limits = new SandboxLimits { Output = 10 } }, TestContext.Current.CancellationToken);

        // Assert
        result.Succeeded.ShouldBeFalse();
        result.TimedOut.ShouldBeFalse();
    }

    [Fact(SkipType = typeof(Podman), SkipUnless = nameof(Podman.IsAvailable), Skip = Podman.MissingReason)]
    public async Task An_isolated_command_sees_no_network_and_no_names_of_this_machine()
    {
        // Arrange
        using var box = new Box();

        // Act
        var result = await box.Run(box.Script("ls /sys/class/net; cat /etc/hosts; cat /etc/resolv.conf 2> /dev/null; hostname"), TestContext.Current.CancellationToken);

        // Assert
        result.Output.Text.ShouldBe("lo\n127.0.0.1 localhost sandbox\n::1 localhost\nsandbox\n");
    }

    [Fact(SkipType = typeof(Podman), SkipUnless = nameof(Podman.IsAvailable), Skip = Podman.MissingReason)]
    public async Task A_setup_command_has_a_network_but_cannot_reach_the_loopback_of_this_machine()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var box = new Box();
        using var service = new TcpListener(IPAddress.Loopback, 0);
        service.Start();
        var port = ((IPEndPoint)service.LocalEndpoint).Port.ToString(CultureInfo.InvariantCulture);
        const string Script = """
            gateway=$(ip route | awk '/^default/ { print $3; exit }')
            test -n "$gateway" && echo network
            for host in 127.0.0.1 169.254.1.2 host.containers.internal "$gateway"; do nc -w 2 "$host" "$PORT" < /dev/null && echo "reached $host"; done
            exit 0
            """;

        // Act
        var result = await box.Run(box.Script(Script) with { Access = SandboxAccess.Setup, Variables = new Dictionary<string, string> { ["PORT"] = port } }, ct);

        // Assert
        result.Output.Text.ShouldBe("network\n");
        service.Pending().ShouldBeFalse();
    }

    [Fact(SkipType = typeof(Podman), SkipUnless = nameof(Podman.IsAvailable), Skip = Podman.MissingReason)]
    public async Task Only_a_setup_command_keeps_changes_to_the_home_directory()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var box = new Box();

        // Act
        var setup = await box.Run(box.Script("echo setup > ~/cache; cat ~/cache") with { Access = SandboxAccess.Setup }, ct);
        var isolated = await box.Run(box.Script("echo changed > ~/cache; echo more > ~/more; cat ~/cache"), ct);

        // Assert
        setup.Output.Text.ShouldBe("setup\n");
        isolated.Output.Text.ShouldBe("changed\n");
        var cache = await File.ReadAllTextAsync(Path.Join(box.Home, "cache"), ct);
        cache.ShouldBe("setup\n");
        Directory.GetFileSystemEntries(box.Home).ShouldHaveSingleItem();
    }

    [Fact(SkipType = typeof(Podman), SkipUnless = nameof(Podman.IsAvailable), Skip = Podman.MissingReason)]
    public async Task A_command_has_no_privileges_and_cannot_change_the_image()
    {
        // Arrange
        using var box = new Box();

        // Act
        var result = await box.Run(box.Script("id -u; grep -E '^(CapEff|CapBnd|NoNewPrivs):' /proc/self/status; grep -c '^overlay / overlay ro,' /proc/mounts"), TestContext.Current.CancellationToken);

        // Assert
        result.Output.Text.ShouldBe("1000\nCapEff:\t0000000000000000\nCapBnd:\t0000000000000000\nNoNewPrivs:\t1\n1\n");
    }

    [Fact(SkipType = typeof(Podman), SkipUnless = nameof(Podman.IsAvailable), Skip = Podman.MissingReason)]
    public async Task A_command_sees_only_the_variables_it_was_given()
    {
        // Arrange
        using var box = new Box();

        // Act
        var result = await box.Run(box.Command("env") with { Variables = new Dictionary<string, string> { ["GIVEN"] = "a b" } }, TestContext.Current.CancellationToken);

        // Assert
        var names = result.Output.Text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(static line => line[..line.IndexOf('=', StringComparison.Ordinal)]);
        string[] sorted = [.. names.Order(StringComparer.Ordinal)];
        sorted.ShouldBe(["GIVEN", "HOME", "HOSTNAME", "PATH", "container"]);
        result.Output.Text.ShouldContain("GIVEN=a b\n", StringComparison.Ordinal);
    }

    [Fact(SkipType = typeof(Podman), SkipUnless = nameof(Podman.IsAvailable), Skip = Podman.MissingReason)]
    public async Task A_link_in_the_workspace_does_not_lead_to_files_of_this_machine()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var box = new Box();
        var secret = Path.Join(box.Home, "..", "secret");
        await File.WriteAllTextAsync(secret, "secret", ct);
        File.CreateSymbolicLink(Path.Join(box.Workspace, "link"), Path.GetFullPath(secret));

        // Act
        var result = await box.Run(box.Command("cat", "link"), ct);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.Output.Text.ShouldBeEmpty();
    }

    [Fact(SkipType = typeof(Podman), SkipUnless = nameof(Podman.IsAvailable), Skip = Podman.MissingReason)]
    public async Task A_command_is_stopped_and_removed_at_its_time_limit()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var box = new Box();

        // Act
        var result = await box.Run(box.Script($"echo started; sleep 60 # {box.Workspace}") with { Limits = new SandboxLimits { Time = TimeSpan.FromSeconds(3) } }, ct);

        // Assert
        result.TimedOut.ShouldBeTrue();
        result.Succeeded.ShouldBeFalse();
        result.Output.Text.ShouldBe("started\n");
        var containers = await Podman.Containers(ct);
        containers.ShouldNotContain(box.Workspace, StringComparison.Ordinal);
    }

    [Fact(SkipType = typeof(Podman), SkipUnless = nameof(Podman.IsAvailable), Skip = Podman.MissingReason)]
    public async Task A_command_is_stopped_and_removed_when_its_files_reach_the_disk_limit()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var box = new Box();
        var limits = new SandboxLimits { Time = TimeSpan.FromMinutes(2), Disk = 10_000_000 };

        // Act
        var result = await box.Run(box.Script($"head -c 50000000 /dev/zero > large; echo written; sleep 120 # {box.Workspace}") with { Limits = limits }, ct);

        // Assert
        (result.DiskLimitReached, result.TimedOut, result.Succeeded).ShouldBe((true, false, false));
        result.Output.Text.ShouldBe("written\n");
        var containers = await Podman.Containers(ct);
        containers.ShouldNotContain(box.Workspace, StringComparison.Ordinal);
    }

    [Fact(SkipType = typeof(Podman), SkipUnless = nameof(Podman.IsAvailable), Skip = Podman.MissingReason)]
    public async Task A_canceled_command_is_stopped_and_removed()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var box = new Box();
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var command = box.Script($"touch started; sleep 60 # {box.Workspace}");
        await box.Sandbox.Prepare(command.Image, ct);

        // Act
        var run = box.Sandbox.Run(command, cancel.Token);
        while (!File.Exists(Path.Join(box.Workspace, "started")) && !run.IsCompleted)
        {
            await Task.Delay(50, ct);
        }

        var running = await Podman.Containers(ct);
        await cancel.CancelAsync();

        // Assert
        Func<Task> canceled = async () => await run;
        await canceled.ShouldThrowAssignableTo<OperationCanceledException>();
        running.ShouldContain(box.Workspace, StringComparison.Ordinal);
        var containers = await Podman.Containers(ct);
        containers.ShouldNotContain(box.Workspace, StringComparison.Ordinal);
    }

    [Fact(SkipType = typeof(Podman), SkipUnless = nameof(Podman.IsAvailable), Skip = Podman.MissingReason)]
    public async Task A_command_cannot_use_more_memory_than_its_limit()
    {
        // Arrange
        using var box = new Box();
        var command = box.Script("x=$(head -c 200000000 /dev/zero | tr '\\0' a); echo ${#x}") with { Limits = new SandboxLimits { Memory = 64 * 1024 * 1024 } };

        // Act
        var result = await box.Run(command, TestContext.Current.CancellationToken);

        // Assert
        result.ExitCode.ShouldBe(137);
    }

    [Fact(SkipType = typeof(Podman), SkipUnless = nameof(Podman.IsAvailable), Skip = Podman.MissingReason)]
    public async Task A_command_cannot_start_more_processes_than_its_limit()
    {
        // Arrange
        using var box = new Box();
        var command = box.Script("for i in $(seq 50); do sleep 5 & done; echo all") with { Limits = new SandboxLimits { Processes = 20 } };

        // Act
        var result = await box.Run(command, TestContext.Current.CancellationToken);

        // Assert
        result.Output.Text.ShouldBeEmpty();
        result.Error.Text.ShouldContain("can't fork", StringComparison.Ordinal);
    }

    [Fact(SkipType = typeof(Podman), SkipUnless = nameof(Podman.IsAvailable), Skip = Podman.MissingReason)]
    public async Task Long_output_keeps_its_end()
    {
        // Arrange
        using var box = new Box();

        // Act
        var result = await box.Run(box.Script("seq 1 200000; echo last") with { Limits = new SandboxLimits { Output = 12 } }, TestContext.Current.CancellationToken);

        // Assert
        result.Output.ShouldBe(new SandboxText("200000\nlast\n", true));
        result.ExitCode.ShouldBe(0);
    }

    [Fact(SkipType = typeof(Podman), SkipUnless = nameof(Podman.IsAvailable), Skip = Podman.MissingReason)]
    public async Task An_image_that_was_not_prepared_is_no_result()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var box = new Box();
        var command = box.Command("true") with { Image = "localhost/missing@sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef" };

        // Act
        Func<Task> run = async () => await box.Sandbox.Run(command, ct);

        // Assert
        var exception = await run.ShouldThrow<InvalidOperationException>();
        exception.Message.ShouldContain("image not known", StringComparison.Ordinal);
    }

    [Fact(SkipType = typeof(Podman), SkipUnless = nameof(Podman.IsAvailable), Skip = Podman.MissingReason)]
    [UnsupportedOSPlatform("windows")]
    public async Task A_command_can_run_its_assets_but_not_change_them()
    {
        // Arrange
        using var box = new Box();
        var assets = Directory.CreateDirectory(Path.Join(box.Home, "..", "assets")).FullName;
        var script = Path.Join(assets, "hello.sh");
        await File.WriteAllTextAsync(script, "#!/bin/sh\necho \"hello $1\"; echo changed > \"$0\" || echo refused", TestContext.Current.CancellationToken);
        File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        // Act
        var result = await box.Run(box.Command("/assets/hello.sh", "agent") with { Assets = Path.GetFullPath(assets) }, TestContext.Current.CancellationToken);

        // Assert
        result.Output.Text.ShouldBe("hello agent\nrefused\n");
    }
}
