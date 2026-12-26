namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests how <see cref="LibvirtNetworksStep"/> stops networks.</summary>
[Trait(TestTraitNames.CapabilityName, "LibvirtNetworks")]
public sealed class LibvirtNetworksStepTests
{
    private const string Id = "11111111-2222-3333-4444-555555555555";

    [Fact]
    public async Task A_running_network_is_planned_without_a_change()
    {
        // Arrange
        using LibvirtScenario host = new();

        // Act
        var observation = await StepRun.Plan(host.Step());

        // Assert
        observation.Descriptions().ShouldBe(["turn the autostart of the network example-net off", "stop the network example-net"]);
        host.Changes.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_apply_turns_the_autostart_off_before_it_stops_the_network()
    {
        // Arrange
        using LibvirtScenario host = new();

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        host.Changes.ShouldBe([$"net-autostart {Id} --disable", $"net-destroy {Id}"]);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task A_network_that_is_unknown_or_already_stopped_needs_no_change(bool exists, bool runs)
    {
        // Arrange
        using LibvirtScenario host = new() { Exists = exists, Active = runs, Autostart = runs };

        // Act
        var observation = await StepRun.Plan(host.Step());

        // Assert
        observation.Kind.ShouldBe(ObservationKind.Satisfied);
    }

    [Fact]
    public async Task A_guest_blocks_every_change()
    {
        // Arrange
        using LibvirtScenario host = new();
        host.Guests.Add("66666666-7777-8888-9999-000000000000");

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.IsBlocked.ShouldBeTrue();
        report.Steps[0].Observed.Reason.ShouldContain("libvirt has guests", StringComparison.Ordinal);
        host.Changes.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_guest_that_appears_during_the_apply_keeps_the_network_running()
    {
        // Arrange
        using LibvirtScenario host = new();
        host.AfterAutostart = () => host.Guests.Add("66666666-7777-8888-9999-000000000000");

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.Failure().ShouldContain("libvirt has guests", StringComparison.Ordinal);
        host.Changes.ShouldBe([$"net-autostart {Id} --disable"]);
    }

    [Fact]
    public async Task A_network_without_a_stored_definition_is_not_stopped()
    {
        // Arrange
        using LibvirtScenario host = new() { Autostart = false, Persistent = false };

        // Act
        var observation = await StepRun.Plan(host.Step());

        // Assert
        observation.Reason.ShouldBe("The network example-net has no persistent definition, so stopping it would remove it.");
    }

    [Fact]
    public async Task A_host_without_libvirt_needs_no_change()
    {
        // Arrange
        using LibvirtScenario host = new();
        host.RemoveClient();

        // Act
        var observation = await StepRun.Plan(host.Step());

        // Assert
        observation.Kind.ShouldBe(ObservationKind.Satisfied);
        host.Runner.Runs.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("usr/sbin/libvirtd")]
    [InlineData("run/libvirt/virtnetworkd-sock")]
    [InlineData("etc/libvirt/qemu/networks/example-net.xml")]
    public async Task A_libvirt_without_its_client_blocks_the_step(string marker)
    {
        // Arrange
        using LibvirtScenario host = new();
        host.RemoveClient();
        host.Write(marker);

        // Act
        var observation = await StepRun.Plan(host.Step());

        // Assert
        observation.Reason.ShouldContain("its client /usr/bin/virsh is not", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("qemu+ssh://host.example.invalid/system", "example-net", "connection must be")]
    [InlineData("qemu:///session", "example-net", "connection must be")]
    [InlineData("qemu:///system", "--all", "stopped[0] must be")]
    [InlineData("qemu:///system", "../x", "stopped[0] must be")]
    public void An_invalid_declaration_is_refused(string connection, string network, string message)
    {
        // Arrange
        Action create = () => _ = new LibvirtNetworksStep(new LibvirtNetworksDeclaration(connection, [network]), ScriptedProcessRunner.InOrder());

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith(message, StringComparison.Ordinal);
    }
}
