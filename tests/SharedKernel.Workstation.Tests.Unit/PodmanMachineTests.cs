namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests when <see cref="PodmanMachineStep"/> creates a virtual machine.</summary>
[Trait(TestTraitNames.CapabilityName, "PodmanMachine")]
public sealed class PodmanMachineTests
{
    private static readonly ProcessOutput Success = new(0, string.Empty);

    [Fact]
    public async Task An_account_without_a_machine_gets_the_default_one()
    {
        // Arrange
        using TemporaryDirectory directory = new();
        var program = Path.Join(directory.Path, "podman");
        await File.WriteAllTextAsync(program, string.Empty, TestContext.Current.CancellationToken);
        var runner = ScriptedProcessRunner.InOrder(Success, Success, new ProcessOutput(0, "podman-machine-default*\n"));

        // Act
        var report = await StepRun.Apply(new PodmanMachineStep(new PodmanMachineDeclaration(program), runner));

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        report.Steps[0].Observed.Descriptions().ShouldBe(["create and start the default virtual machine of Podman, whose image is downloaded"]);
        report.Steps[0].Observed.PlannedChanges[0].Privilege.ShouldBe(ChangePrivilege.Unprivileged);
        runner.Runs.Select(static run => string.Join(' ', run.Arguments)).ShouldBe(["machine list --quiet", "machine init --now", "machine list --quiet"]);
        runner.Runs.All(run => run.FileName == program && !run.StartInfo.Environment.ContainsKey("CONTAINER_HOST")).ShouldBeTrue();
    }

    [Fact]
    public async Task A_present_machine_stays_as_it_is()
    {
        // Arrange
        using TemporaryDirectory directory = new();
        var program = Path.Join(directory.Path, "podman");
        await File.WriteAllTextAsync(program, string.Empty, TestContext.Current.CancellationToken);
        var runner = ScriptedProcessRunner.InOrder(new ProcessOutput(0, "other\n"));

        // Act
        var report = await StepRun.Apply(new PodmanMachineStep(new PodmanMachineDeclaration(program), runner));

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        runner.Runs.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task A_missing_program_and_a_failing_one_are_reported()
    {
        // Arrange
        using TemporaryDirectory directory = new();
        var program = Path.Join(directory.Path, "podman");
        await File.WriteAllTextAsync(program, string.Empty, TestContext.Current.CancellationToken);
        var failing = ScriptedProcessRunner.InOrder(new ProcessOutput(125, string.Empty, "Broken."));

        // Act
        var missing = await StepRun.Plan(IdleStep.Of(new PodmanMachineDeclaration(program + ".other")));
        var broken = await StepRun.Plan(new PodmanMachineStep(new PodmanMachineDeclaration(program), failing));

        // Assert
        missing.Reason.ShouldBe($"{program}.other is not installed.");
        broken.Reason.ShouldBe("podman machine list failed with exit code 125. Broken.");
    }

    [Theory]
    [InlineData("podman")]
    [InlineData("")]
    [InlineData("bin/podman")]
    public void A_program_without_an_absolute_path_is_refused(string program)
    {
        // Arrange
        Action create = () => _ = IdleStep.Of(new PodmanMachineDeclaration(program));

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith("program must be the absolute path of podman.", StringComparison.Ordinal);
    }
}
