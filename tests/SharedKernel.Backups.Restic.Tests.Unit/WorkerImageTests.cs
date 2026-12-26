using System.Security.Cryptography;

namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>Tests which files are recognized as the worker.</summary>
[Trait(TestTraitNames.CapabilityName, "WindowsBackupTask")]
public sealed class WorkerImageTests
{
    private const ushort Arm64 = 0xaa64;
    private const ushort Library = 0x2022;

    [Fact]
    public void A_native_program_with_the_identity_is_the_worker()
    {
        // Act
        var isWorker = WorkerImage.IsWorker(WindowsTaskScenario.Image(WorkerImage.Identity));

        // Assert
        isWorker.ShouldBeTrue();
    }

    [Fact]
    public async Task Any_other_file_is_not_the_worker()
    {
        // Arrange
        byte[] bundle = [.. WorkerImage.Identity, .. SHA256.HashData(".net core bundle\n"u8)];
        byte[][] images =
        [
            [],
            WindowsTaskScenario.Image("another program"u8),
            WindowsTaskScenario.Image(WorkerImage.Identity, machine: Arm64),
            WindowsTaskScenario.Image(WorkerImage.Identity, characteristics: Library),
            WindowsTaskScenario.Image(bundle),
            [.. await File.ReadAllBytesAsync(typeof(WorkerImageTests).Assembly.Location, TestContext.Current.CancellationToken), .. WorkerImage.Identity],
        ];

        // Act
        var recognized = images.Where(WorkerImage.IsWorker);

        // Assert
        recognized.ShouldBeEmpty();
    }
}
