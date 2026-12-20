using System.Globalization;

namespace SharedKernel.DevContainers.Tests.Unit;

/// <summary>Tests how the isolated Podman teardown finds owned processes and recreated paths in a fake proc tree.</summary>
[Trait(TestTraitNames.CategoryName, TestTraits.CommandLineCategory)]
public sealed class IsolatedPodmanQuiescenceTests
{
    private const string EngineEntry = "CONTAINERS_CONF=/tmp/sharedkernel-podman-a1/containers.conf";
    private const string Root = "/tmp/sharedkernel-podman-a1";

    [Fact]
    public void Only_processes_that_inherited_the_engine_or_name_its_paths_are_owned()
    {
        // Arrange
        using var proc = new TemporaryDirectory();
        FakeProcTree.AddProcess(proc.Path, 30, "VBCSCompiler", ["HOME=/home/user", EngineEntry], ["dotnet", "VBCSCompiler.dll"]);
        FakeProcTree.AddProcess(proc.Path, 20, "conmon", ["HOME=/home/user"], ["conmon", "-b", Root + "/graph/overlay-containers/c1/userdata"]);
        FakeProcTree.AddProcess(proc.Path, 40, "conmon", ["HOME=/home/user"], ["conmon", "-b", Root + "0/graph"]);
        FakeProcTree.AddProcess(proc.Path, 50, "VBCSCompiler", ["CONTAINERS_CONF=/tmp/other/containers.conf"], ["dotnet"]);
        FakeProcTree.AddProcess(proc.Path, Environment.ProcessId, "wrapper", [EngineEntry], ["dotnet", "repo"]);
        _ = Directory.CreateDirectory(Path.Combine(proc.Path, "60"));
        _ = Directory.CreateDirectory(Path.Combine(proc.Path, "self"));
        var nameless = Directory.CreateDirectory(Path.Combine(proc.Path, "70")).FullName;
        File.WriteAllText(Path.Combine(nameless, "environ"), EngineEntry + "\0");
        var quiescence = new IsolatedPodmanQuiescence(proc.Path, [EngineEntry], [Root + "/"]);

        // Act
        var owned = quiescence.FindOwned();

        // Assert
        owned.ShouldBe([(20, "conmon"), (30, "VBCSCompiler"), (70, "exited")]);
    }

    [Fact]
    public async Task An_owned_process_that_never_exits_is_reported_with_at_most_eight_names()
    {
        // Arrange
        using var proc = new TemporaryDirectory();
        for (var pid = 101; pid <= 110; pid++)
        {
            FakeProcTree.AddProcess(proc.Path, pid, "dcp", [EngineEntry], ["dcp"]);
        }

        var quiescence = new IsolatedPodmanQuiescence(proc.Path, [EngineEntry], [Root]);
        Func<Task> wait = async () => await quiescence.WaitForOwnedExit(TimeSpan.Zero, TestContext.Current.CancellationToken);

        // Act
        var failure = await wait.ShouldThrow<InvalidOperationException>();

        // Assert
        failure.Message.ShouldBe(
            "Owned processes still run after the private engine teardown: 101 (dcp), 102 (dcp), 103 (dcp), 104 (dcp), 105 (dcp), "
            + "106 (dcp), 107 (dcp), 108 (dcp) and 2 more.");
    }

    [Fact]
    public async Task A_control_character_in_a_process_name_is_escaped()
    {
        // Arrange
        using var proc = new TemporaryDirectory();
        FakeProcTree.AddProcess(proc.Path, 7, "evil\u001b[2J", [EngineEntry], ["evil"]);
        var quiescence = new IsolatedPodmanQuiescence(proc.Path, [EngineEntry], [Root]);
        Func<Task> wait = async () => await quiescence.WaitForOwnedExit(TimeSpan.Zero, TestContext.Current.CancellationToken);

        // Act
        var failure = await wait.ShouldThrow<InvalidOperationException>();

        // Assert
        failure.Message.ShouldNotContain("\u001b", StringComparison.Ordinal);
        failure.Message.ShouldContain("7 (evil", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Removal_is_quiescent_when_the_paths_stay_removed_and_no_owned_process_runs()
    {
        // Arrange
        using var proc = new TemporaryDirectory();
        using var removed = new TemporaryDirectory();
        var root = Path.Combine(removed.Path, "engine");
        FakeProcTree.AddProcess(proc.Path, 9, "bash", ["HOME=/home/user"], ["bash"]);
        var quiescence = new IsolatedPodmanQuiescence(proc.Path, [EngineEntry], [root]);

        // Act
        await quiescence.VerifyRemoved(TestContext.Current.CancellationToken);

        // Assert
        Path.Exists(root).ShouldBeFalse();
    }

    [Fact]
    public async Task An_owned_process_after_removal_breaks_quiescence()
    {
        // Arrange
        using var proc = new TemporaryDirectory();
        using var removed = new TemporaryDirectory();
        FakeProcTree.AddProcess(proc.Path, 11, "podman", ["HOME=/home/user"], ["podman", "--root", Path.Combine(removed.Path, "engine", "graph")]);
        var quiescence = new IsolatedPodmanQuiescence(proc.Path, [EngineEntry], [Path.Combine(removed.Path, "engine")]);
        Func<Task> verify = async () => await quiescence.VerifyRemoved(TestContext.Current.CancellationToken);

        // Act
        var failure = await verify.ShouldThrow<InvalidOperationException>();

        // Assert
        failure.Message.ShouldBe("Owned processes run after the private engine was removed: 11 (podman).");
    }

    [Fact]
    public async Task A_recreated_path_breaks_quiescence()
    {
        // Arrange
        using var proc = new TemporaryDirectory();
        using var recreated = new TemporaryDirectory();
        var quiescence = new IsolatedPodmanQuiescence(proc.Path, [EngineEntry], [recreated.Path]);
        Func<Task> verify = async () => await quiescence.VerifyRemoved(TestContext.Current.CancellationToken);

        // Act
        var failure = await verify.ShouldThrow<InvalidOperationException>();

        // Assert
        failure.Message.ShouldBe("The private engine paths were recreated after removal.");
    }

    [Fact]
    public async Task Without_a_lingering_dns_daemon_nothing_is_signalled()
    {
        // Arrange
        using var proc = new TemporaryDirectory();
        using var run = new TemporaryDirectory();
        _ = Directory.CreateDirectory(Path.Combine(proc.Path, "self"));
        List<string> signals = [];
        var quiescence = new IsolatedPodmanQuiescence(proc.Path, [EngineEntry], [Root]);

        // Act
        var report = await quiescence.EndDnsServers(run.Path, (name, pid, _) =>
        {
            signals.Add($"{name} {pid}");
            return Task.FromResult(true);
        }, TestContext.Current.CancellationToken);

        // Assert
        report.ShouldBeNull();
        signals.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_dns_daemon_that_still_holds_network_entries_is_terminated_without_a_reload()
    {
        // Arrange
        using var proc = new TemporaryDirectory();
        using var run = new TemporaryDirectory();
        var configuration = FakeProcTree.AddDnsServer(proc.Path, 31, run.Path);
        await File.WriteAllTextAsync(Path.Combine(configuration, "aardvark.pid"), "31", TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(Path.Combine(configuration, "stale-network"), "entry", TestContext.Current.CancellationToken);
        List<string> signals = [];
        var quiescence = new IsolatedPodmanQuiescence(proc.Path, [EngineEntry], [Root]);

        // Act
        var report = await quiescence.EndDnsServers(run.Path, (name, pid, _) =>
        {
            signals.Add($"{name} {pid}");
            Directory.Delete(Path.Combine(proc.Path, pid.ToString(CultureInfo.InvariantCulture)), recursive: true);
            return Task.FromResult(true);
        }, TestContext.Current.CancellationToken);

        // Assert
        signals.ShouldBe(["TERM 31"], "a reload cannot end a daemon whose configuration still names networks");
        report.ShouldBe("The private aardvark-dns PID(s) 31 outlived container teardown; SIGTERM ended them.");
    }

    [Fact]
    public void A_process_filesystem_that_cannot_be_listed_fails_closed()
    {
        // Arrange
        using var parent = new TemporaryDirectory();
        var quiescence = new IsolatedPodmanQuiescence(Path.Combine(parent.Path, "missing"), [EngineEntry], [Root]);
        Action find = () => _ = quiescence.FindOwned();

        // Act
        var failure = find.ShouldThrow<InvalidOperationException>();

        // Assert
        failure.Message.ShouldBe("The owned processes of the private engine could not be listed.");
    }
}
