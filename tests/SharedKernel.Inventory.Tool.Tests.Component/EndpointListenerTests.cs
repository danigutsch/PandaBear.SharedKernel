namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves the port checks against real loopback sockets: an open port, a refusing port and a port that drops are told apart.</summary>
public sealed class EndpointListenerTests
{
    [Fact]
    public async Task Open_and_closed_ports_pass_when_they_are_what_was_declared()
    {
        // Arrange
        using var f = new EndpointsFixture();
        using var sockets = new EndpointSockets();
        int open = sockets.Open(), closed = sockets.Closed();

        // Act
        var result = await f.Run("listeners", EndpointDeclarations.Ports([open], [closed]));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain($"OK 127.0.0.1:{open} accepts connections", StringComparison.Ordinal);
        result.Output.ShouldContain($"OK 127.0.0.1:{closed} refuses connections, as declared", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_listener_that_should_be_open_but_is_stopped_fails_and_passes_once_it_runs_again()
    {
        // Arrange
        using var f = new EndpointsFixture();
        using var sockets = new EndpointSockets();
        var stopped = sockets.Closed();

        // Act
        var result = await f.Run("listeners", EndpointDeclarations.Ports([stopped], []));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain($"FAIL 127.0.0.1:{stopped} must be open: closed (refused)", StringComparison.Ordinal);
        var listenersRun = await f.Run("listeners", EndpointDeclarations.Ports([sockets.Open()], []));
        listenersRun.ShouldNotLeakSecrets();
        listenersRun.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task A_port_that_should_be_closed_but_accepts_fails_and_passes_once_it_refuses()
    {
        // Arrange
        using var f = new EndpointsFixture();
        using var sockets = new EndpointSockets();
        var opened = sockets.Open();

        // Act
        var result = await f.Run("listeners", EndpointDeclarations.Ports([], [opened]));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain($"FAIL 127.0.0.1:{opened} must be closed, but it accepts connections", StringComparison.Ordinal);
        var listenersRun = await f.Run("listeners", EndpointDeclarations.Ports([], [sockets.Closed()]));
        listenersRun.ShouldNotLeakSecrets();
        listenersRun.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task A_port_that_drops_connections_is_told_apart_from_one_that_refuses()
    {
        // Arrange
        using var f = new EndpointsFixture();
        using var sockets = new EndpointSockets();
        var silent = await sockets.Silent();

        // Act
        var asOpen = await f.Run("listeners", EndpointDeclarations.Ports([silent], []), "0.4");

        // Assert
        asOpen.ShouldNotLeakSecrets();
        asOpen.ExitCode.ShouldBe(1);
        asOpen.Output.ShouldContain($"FAIL 127.0.0.1:{silent} must be open: no answer (filtered or dropped)", StringComparison.Ordinal);
        var asClosed = await f.Run("listeners", EndpointDeclarations.Ports([], [silent]), "0.4");
        asClosed.ShouldNotLeakSecrets();
        asClosed.ExitCode.ShouldBe(0, asClosed.Output);
        asClosed.Output.ShouldContain("does not answer (filtered or dropped); nothing accepts a connection, but the port is not proven closed", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_network_failure_leaves_a_closed_port_unproven_and_failed()
    {
        // Arrange
        using var f = new EndpointsFixture();

        // Act
        var result = await f.Run("listeners", "version: 1\nlisteners:\n  address: 255.255.255.255\n  closed: [9]\n", "0.4");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL 255.255.255.255:9 must be closed:", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_census_is_read_from_the_declared_file_and_an_unreadable_one_exits_with_two_before_any_probe()
    {
        // Arrange
        using var f = new EndpointsFixture();
        using var sockets = new EndpointSockets();
        var declaration = EndpointDeclarations.Ports([sockets.Open()], [], "\n  census:\n    file: census/ss.txt\n    format: ss");

        // Act
        var missing = await f.Run("listeners", declaration);

        // Assert
        missing.ShouldNotLeakSecrets();
        missing.ExitCode.ShouldBe(2);
        missing.Output.ShouldContain("UNPROVEN 127.0.0.1: could not read the listener census:", StringComparison.Ordinal);
        missing.Output.ShouldNotContain("accepts connections", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_census_with_reach_flags_a_loopback_pin_that_answers_and_passes_when_the_pin_holds()
    {
        // Arrange
        using var f = new EndpointsFixture();
        using var sockets = new EndpointSockets();
        int served = sockets.Open(), leaking = sockets.Open(), pinned = sockets.Closed();
        f.Write("census/ss.txt", $"LISTEN 0 4096 0.0.0.0:{served} 0.0.0.0:*\nLISTEN 0 4096 127.0.0.1:{leaking} 0.0.0.0:*\nLISTEN 0 4096 127.0.0.1:{pinned} 0.0.0.0:*\n");
        var census = $"\n  census:\n    file: census/ss.txt\n    format: ss\n    reach: true\n    declared: [\"0.0.0.0:{served}\"]";

        // Act
        var result = await f.Run("listeners", EndpointDeclarations.Ports([], [], census));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1, result.Output);
        result.Output.ShouldContain($"reachability from this host: 127.0.0.1:{served} open", StringComparison.Ordinal);
        result.Output.ShouldContain($"reachability from this host: 127.0.0.1:{pinned} closed (refused)", StringComparison.Ordinal);
        result.Output.ShouldContain($"FAIL unpinned 127.0.0.1:{leaking}: bound to loopback or the tailnet, yet port {leaking} answers from this host", StringComparison.Ordinal);
        result.Output.ShouldContain("1 finding(s); declare each in the census policy or take the listener away", StringComparison.Ordinal);
        f.Write("census/ss.txt", $"LISTEN 0 4096 0.0.0.0:{served} 0.0.0.0:*\nLISTEN 0 4096 127.0.0.1:{pinned} 0.0.0.0:*\n");
        var repaired = await f.Run("listeners", EndpointDeclarations.Ports([], [], census));
        repaired.ShouldNotLeakSecrets();
        repaired.ExitCode.ShouldBe(0, repaired.Output);
        repaired.Output.ShouldContain("OK every reachable listener is declared, and every declaration is live", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_undeclared_listener_and_a_stale_expectation_fail_by_kind_without_any_connection_when_reach_is_off()
    {
        // Arrange
        using var f = new EndpointsFixture();
        f.Write("ss.txt", "LISTEN 0 128 0.0.0.0:22 0.0.0.0:*\nLISTEN 0 128 0.0.0.0:8080 0.0.0.0:*\nLISTEN 0 128 [::]:443 [::]:*\nLISTEN 0 128 127.0.0.1:5432 0.0.0.0:*\n");
        const string Census = "\n  census:\n    file: ss.txt\n    format: ss\n    expected:\n      - port: 22\n        reason: remote shell\n      - port: 9999\n        reason: gone since last quarter";
        var declaration = "version: 1\nlisteners:\n  address: 127.0.0.1" + Census;

        // Act
        var result = await f.Run("listeners", declaration);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL undeclared 0.0.0.0:8080: listening where the segment can reach it, declared nowhere", StringComparison.Ordinal);
        result.Output.ShouldContain("FAIL undeclared_v6 [::]:443:", StringComparison.Ordinal);
        result.Output.ShouldContain("FAIL stale 9999: 9999 is expected, but nothing is listening on it", StringComparison.Ordinal);
        result.Output.ShouldContain("WARNING globally routable IPv6 ports 443:", StringComparison.Ordinal);
        result.Output.ShouldContain("edge NEVER attested", StringComparison.Ordinal);
        result.Output.ShouldContain("3 finding(s)", StringComparison.Ordinal);
        result.Output.ShouldNotContain("5432", StringComparison.Ordinal);
        result.Output.ShouldNotContain("reachability", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_census_that_declares_everything_passes_and_states_when_the_edge_was_last_attested()
    {
        // Arrange
        using var f = new EndpointsFixture();
        f.Write("ss.txt", "LISTEN 0 128 0.0.0.0:22 0.0.0.0:*\nLISTEN 0 128 [::]:443 [::]:*\nLISTEN 0 128 100.101.102.103:443 0.0.0.0:*\nLISTEN 0 128 0.0.0.0:2049 0.0.0.0:*\n");
        const string Census = "\n  census:\n    file: ss.txt\n    format: ss\n    edgeAttested: 2026-03-01\n    expected:\n      - port: 22\n        reason: remote shell\n    expectedV6:\n      - port: 443-444\n        reason: public web\n    switched:\n      - port: 2049\n        reason: only while the file service runs here";

        // Act
        var result = await f.Run("listeners", "version: 1\nlisteners:\n  address: 127.0.0.1" + Census);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("edge attested 2026-03-01 from off the line", StringComparison.Ordinal);
        result.Output.ShouldContain("OK every reachable listener is declared, and every declaration is live", StringComparison.Ordinal);
    }
}
