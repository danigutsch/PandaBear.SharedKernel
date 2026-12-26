using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests on which hosts <see cref="CpuPackagesStep"/> installs a package.</summary>
[Trait(TestTraitNames.CapabilityName, "CpuPackages")]
[SupportedOSPlatform("linux")]
public sealed class CpuPackagesTests
{
    [LinuxFact]
    public async Task A_physical_host_gets_the_package_of_its_vendor()
    {
        // Arrange
        using CpuScenario host = new();

        // Act
        var plan = await StepRun.Plan(host.Step());
        var planned = host.System.Commands;
        var report = await StepRun.Apply(host.Step());

        // Assert
        plan.Descriptions().ShouldBe(["install the package example-microcode for the processor of ExampleVendor"]);
        planned.ShouldBeEmpty();
        report.IsComplete.ShouldBeTrue(report.Failure());
        host.System.Commands.ShouldBe(
            ["env DEBIAN_FRONTEND=noninteractive /usr/bin/apt-get --assume-yes --no-install-recommends --no-remove install -- example-microcode"]);
        await StepRun.ShouldBeSatisfied(host.Step());
    }

    [LinuxTheory]
    [InlineData("kvm\n", "ExampleVendor")]
    [InlineData("wsl\n", "ExampleVendor")]
    [InlineData("none\n", "OtherVendor")]
    [InlineData("none\n", null)]
    public async Task Another_host_needs_no_package(string virtualization, string? vendor)
    {
        // Arrange
        using CpuScenario host = new();
        host.Virtualization = new ProcessOutput(virtualization == "none\n" ? 1 : 0, virtualization);
        host.System.Write("proc/cpuinfo", vendor is null ? "processor\t: 0\n" : $"processor\t: 0\nvendor_id\t: {vendor}\n");

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.IsComplete.ShouldBeTrue(report.Steps[0].Observed.Reason);
        host.System.Commands.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task A_host_that_does_not_tell_its_kind_blocks_the_step()
    {
        // Arrange
        using CpuScenario host = new();
        host.Virtualization = new ProcessOutput(1, string.Empty, "Refused.");

        // Act
        var observation = await StepRun.Plan(host.Step());

        // Assert
        observation.Reason.ShouldBe("systemd-detect-virt failed with exit code 1. Refused.");
    }

    [LinuxFact]
    public async Task A_package_database_that_cannot_be_read_blocks_the_step()
    {
        // Arrange
        using CpuScenario host = new();
        host.Package = new ProcessOutput(2, string.Empty, "Locked.");

        // Act
        var observation = await StepRun.Plan(host.Step());

        // Assert
        observation.Reason.ShouldBe("dpkg-query example-microcode failed with exit code 2. Locked.");
    }

    [LinuxFact]
    public async Task A_failure_of_apt_is_reported()
    {
        // Arrange
        using CpuScenario host = new();
        host.System.Fails = static _ => true;

        // Act
        var report = await StepRun.Apply(host.Step());

        // Assert
        report.Failure().ShouldEndWith("failed with exit code 1. Refused.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("example-")]
    [InlineData("example+")]
    [InlineData("example/unstable")]
    [InlineData("example=1")]
    [InlineData("example^")]
    [InlineData("exam.ple")]
    [InlineData("-o")]
    [InlineData("Example")]
    [InlineData("a b")]
    [InlineData("")]
    [InlineData(null)]
    public void A_word_that_apt_reads_as_more_than_a_name_is_refused(string? package)
    {
        // Arrange
        Action create = () => _ = IdleStep.Of(new CpuPackagesDeclaration(new Dictionary<string, string> { ["ExampleVendor"] = package! }));

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith("vendors.ExampleVendor must be the name of an apt package", StringComparison.Ordinal);
    }

    [Fact]
    public void No_vendor_and_a_vendor_that_is_no_word_are_refused()
    {
        // Arrange
        Action empty = static () => _ = IdleStep.Of(new CpuPackagesDeclaration(new Dictionary<string, string>()));
        Action spaced = static () => _ = IdleStep.Of(new CpuPackagesDeclaration(new Dictionary<string, string> { ["Example Vendor"] = "example" }));

        // Act
        var first = empty.ShouldThrow<ArgumentException>();
        var second = spaced.ShouldThrow<ArgumentException>();

        // Assert
        first.Message.ShouldStartWith("vendors must have at least one vendor.", StringComparison.Ordinal);
        second.Message.ShouldStartWith("vendors must have names of ASCII letters and digits", StringComparison.Ordinal);
    }
}
