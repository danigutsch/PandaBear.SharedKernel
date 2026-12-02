using System.Text;
using static SharedKernel.Secrets.Tool.Tests.SecretsToolHarness;

namespace SharedKernel.Secrets.Tool.Tests;

/// <summary>Moves real generated age and SOPS files then decrypts them with the original identity.</summary>
[Trait(TestTraitNames.CapabilityName, "Secrets")]
public sealed class RealCiphertextMoveTests
{
    [Theory(SkipType = typeof(RealPrograms), SkipUnless = nameof(RealPrograms.AllAvailable), Skip = "age, age-keygen, and sops are required.")]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Real_encryption_then_move_preserves_the_bytes_mode_and_decryption(bool sops)
    {
        // Arrange
        using var repository = CreateRepository(null);
        var token = TestContext.Current.CancellationToken;
        var runner = new SystemToolRunner();
        string key = Path.Join(repository.Path, "fixture.key");
        var keygen = await Run(repository.Path, runner, RealPrograms.Find, null, null, "keygen", "--output", key, "--force");
        string recipient = RealPrograms.RecipientFrom(keygen.Output);
        byte[] content = Encoding.UTF8.GetBytes("message: private-fixture\n");
        string original = sops ? "secrets/first.sops.yaml" : "first.age";
        string target = sops ? "secrets/folder/second.sops.yml" : "folder/second.age";
        string originalPath = Path.Join(repository.Path, original);
        string targetPath = Path.Join(repository.Path, target);
        Directory.CreateDirectory(Path.GetDirectoryName(targetPath)!);
        if (sops)
        {
            WriteFile(repository.Path, SecretsConfigurationFile.RelativePath, TestRecipients.Config(1, recipient));
            var encrypt = await Run(repository.Path, runner, RealPrograms.Find, content, null, "encrypt", original, "--force");
            encrypt.ExitCode.ShouldBe(0);
        }
        else
        {
            using var encrypted = await runner.Run(new ToolRequest(RealPrograms.Find("age")!, ["-r", recipient, "-o", originalPath], standardInput: content), token);
            encrypted.ExitCode.ShouldBe(0);
        }

        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(originalPath, UnixFileMode.UserRead);
        }

        byte[] before = await File.ReadAllBytesAsync(originalPath, token);

        // Act
        var moved = await Engine(repository.Path).MoveFile(original, target, token);

        // Assert
        moved.IsSuccess.ShouldBeTrue(moved.ErrorDetails?.Detail);
        byte[] after = await File.ReadAllBytesAsync(targetPath, token);
        after.ShouldBe(before);
        File.Exists(originalPath).ShouldBeFalse();
        if (!OperatingSystem.IsWindows())
        {
            File.GetUnixFileMode(targetPath).ShouldBe(UnixFileMode.UserRead);
        }

        if (sops)
        {
            var recovered = await Run(repository.Path, runner, RealPrograms.Find, null, null, "decrypt", target, "--identity", key);
            recovered.ExitCode.ShouldBe(0);
            recovered.Plaintext.ShouldBe(content);
        }
        else
        {
            using var recovered = await runner.Run(new ToolRequest(RealPrograms.Find("age")!, ["-d", "-i", key, targetPath]), token);
            recovered.ExitCode.ShouldBe(0);
            byte[] plaintext = recovered.StandardOutput.AsSpan().ToArray();
            plaintext.ShouldBe(content);
        }
    }
}
