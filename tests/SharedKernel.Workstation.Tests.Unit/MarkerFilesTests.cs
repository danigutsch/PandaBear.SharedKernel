using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests where <see cref="MarkerFilesStep"/> creates an empty file, and what it leaves alone.</summary>
[Trait(TestTraitNames.CapabilityName, "MarkerFiles")]
[SupportedOSPlatform("linux")]
public sealed class MarkerFilesTests
{
    private const string Marker = "/etc/containers/nodocker";

    private static readonly MarkerFilesDeclaration Declaration = new([Marker]);

    [LinuxFact]
    public async Task An_apply_creates_an_empty_file_that_everyone_can_read()
    {
        // Arrange
        using SystemScenario system = new();
        MarkerFilesStep step = new(Declaration, system.RuntimeDirectory, system.Observer, system.Privileged) { SystemRoot = system.Root };

        // Act
        var plan = await StepRun.Plan(step);
        var planned = system.Commands;
        var report = await StepRun.Apply(step);

        // Assert
        plan.Descriptions().ShouldBe([$"create the empty file {Marker}"]);
        planned.ShouldBeEmpty();
        report.IsComplete.ShouldBeTrue(report.Failure());
        system.Read(Marker).ShouldBe(string.Empty);
        system.Commands.ShouldBe([$"install 0644 {Marker}"]);
        await StepRun.ShouldBeSatisfied(step);
    }

    [LinuxFact]
    public async Task A_present_file_with_content_counts_and_stays()
    {
        // Arrange
        using SystemScenario system = new();
        system.Write(Marker, "note\n");
        MarkerFilesStep step = new(Declaration, system.RuntimeDirectory, system.Observer, system.Privileged) { SystemRoot = system.Root };

        // Act
        var report = await StepRun.Apply(step);

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        system.Read(Marker).ShouldBe("note\n");
        system.Commands.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_link_a_file_of_another_owner_and_one_that_others_can_write_block_the_step()
    {
        // Arrange
        using SystemScenario linked = new();
        linked.Write("etc/containers/other", string.Empty);
        File.CreateSymbolicLink(linked.PathOf(Marker), linked.PathOf("etc/containers/other"));
        using SystemScenario foreign = new();
        foreign.Write(Marker, string.Empty).Ownership = new ProcessOutput(0, "1000:1000\n");
        using SystemScenario open = new();
        open.Write(Marker, string.Empty);
        File.SetUnixFileMode(open.PathOf(Marker), SystemScenario.Readable | UnixFileMode.OtherWrite);
        SystemScenario[] systems = [linked, foreign, open];

        // Act
        List<StepObservation> observations = [];
        foreach (var system in systems)
        {
            observations.Add(await StepRun.Plan(
                new MarkerFilesStep(Declaration, system.RuntimeDirectory, system.Observer, system.Privileged) { SystemRoot = system.Root }));
        }

        // Assert
        observations[0].Reason.ShouldBe($"{Marker} must be a regular file of root that neither its group nor others can write to.");
        observations[1].Reason.ShouldStartWith($"{Marker} must belong to root and its group", StringComparison.Ordinal);
        observations[2].Reason.ShouldBe($"{Marker} must be a regular file of root that neither its group nor others can write to.");
    }

    [LinuxFact]
    public async Task A_failure_leaves_no_file()
    {
        // Arrange
        using SystemScenario system = new() { Fails = static command => command.StartsWith("install", StringComparison.Ordinal) };
        MarkerFilesStep step = new(Declaration, system.RuntimeDirectory, system.Observer, system.Privileged) { SystemRoot = system.Root };

        // Act
        var report = await StepRun.Apply(step);

        // Assert
        report.Failure().ShouldContain("The previous files were restored.", StringComparison.Ordinal);
        system.Read(Marker).ShouldBeNull();
        system.Commands[^1].ShouldBe($"rm -f -- {Marker}");
    }

    [Theory]
    [InlineData("/etc/containers")]
    [InlineData("/etc/containers/other")]
    [InlineData("/etc/containers/../containers/nodocker")]
    [InlineData("/etc/nologin")]
    [InlineData("/forcefsck")]
    [InlineData(null)]
    public void A_path_outside_the_built_in_ones_is_refused(string? path)
    {
        // Arrange
        Action create = () => _ = IdleStep.Of(new MarkerFilesDeclaration([path!]));

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith("paths[0] must be /etc/cloud/cloud-init.disabled or /etc/containers/nodocker.", StringComparison.Ordinal);
    }

    [Fact]
    public void No_path_is_refused()
    {
        // Arrange
        Action create = static () => _ = IdleStep.Of(new MarkerFilesDeclaration([]));

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith("paths must have at least one path.", StringComparison.Ordinal);
    }
}
