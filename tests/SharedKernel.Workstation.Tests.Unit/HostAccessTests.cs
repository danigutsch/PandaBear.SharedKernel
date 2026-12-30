using System.Diagnostics;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests how <see cref="HostAccess"/> reaches programs and guests of the real host.</summary>
[Trait(TestTraitNames.CapabilityName, "GuestVm")]
public sealed class HostAccessTests
{
    [LinuxFact]
    public async Task A_program_gets_the_input_and_only_its_errors_are_kept()
    {
        // Arrange
        ProcessStartInfo shell = new("/bin/sh", ["-c", "echo ignored; cat >&2; exit 3"]);

        // Act
        var output = await HostAccess.SendInput(shell, "example"u8.ToArray(), TestContext.Current.CancellationToken);

        // Assert
        (output.ExitCode, output.StandardOutput, output.StandardError).ShouldBe((3, string.Empty, "example"));
    }

    [Fact]
    public async Task A_guest_without_a_valid_address_is_not_contacted()
    {
        // Arrange
        Func<Task> probe = async () => await HostAccess.ProbeGuest("example0", "guest.example.invalid", 22, TestContext.Current.CancellationToken);

        // Act
        var exception = await probe.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe("The address of the guest is not valid.");
    }
}
