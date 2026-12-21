using static SharedKernel.Secrets.Tool.Tests.Component.SecretsToolHarness;

namespace SharedKernel.Secrets.Tool.Tests.Component;

/// <summary>Verifies that a repository edit applies only to the directory the operator reviewed.</summary>
[Trait(TestTraitNames.CapabilityName, "Secrets")]
public sealed class ReviewedParentTests
{
    [Fact]
    public async Task An_existing_recovery_file_is_preserved_and_a_fresh_edit_can_retry()
    {
        // Arrange
        string original = TestRecipients.Config(1, TestRecipients.First);
        using var root = SecretsToolScenario.Configured(original);
        string policy = Path.Join(root.Root, SecretsConfigurationFile.RelativePath);
        string retained = policy + ".moving";
        var token = TestContext.Current.CancellationToken;
        await File.WriteAllTextAsync(retained, "previous edit", token);
        var repository = MetadataRepository(root.Root);
        var mode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead;
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(policy, mode);
        }

        // Act
        var first = await repository.EditCreationRules(text => text + "\n", token);

        // Assert
        first.IsFailure.ShouldBeTrue();
        string recovery = await File.ReadAllTextAsync(retained, token);
        recovery.ShouldBe("previous edit");
        string unchanged = await File.ReadAllTextAsync(policy, token);
        unchanged.ShouldBe(original);
        Directory.EnumerateFiles(Path.GetDirectoryName(policy)!).Count().ShouldBe(2);

        File.Move(retained, Path.Join(root.Root, "recovered"));
        var repeat = await repository.EditCreationRules(text => text + "\n", token);
        repeat.IsSuccess.ShouldBeTrue();
        string saved = await File.ReadAllTextAsync(policy, token);
        saved.ShouldBe(original + "\n");
        Directory.EnumerateFiles(Path.GetDirectoryName(policy)!).ShouldHaveSingleItem();
        if (!OperatingSystem.IsWindows())
        {
            File.GetUnixFileMode(policy).ShouldBe(mode);
        }
    }

    [Fact]
    public async Task The_reviewed_parent_cannot_be_substituted_during_an_edit()
    {
        // Arrange
        string original = TestRecipients.Config(1, TestRecipients.First);
        using var root = SecretsToolScenario.Configured(original);
        string name = Path.GetFileName(SecretsConfigurationFile.RelativePath);
        string checkout = Path.Join(root.Root, ".config");
        string prior = Path.Join(root.Root, "previous-config");
        var token = TestContext.Current.CancellationToken;

        // Act
        var result = await MetadataRepository(root.Root).EditCreationRules(current =>
        {
            if (OperatingSystem.IsWindows())
            {
                Action rename = () => Directory.Move(checkout, prior);
                rename.ShouldThrow<IOException>();
                return current + "\n";
            }

            Directory.Move(checkout, prior);
            Directory.CreateDirectory(checkout);
            File.Copy(Path.Join(prior, name), Path.Join(checkout, name));
            return current + "\n";
        }, token);

        // Assert
        if (OperatingSystem.IsWindows())
        {
            result.IsSuccess.ShouldBeTrue();
            string saved = await File.ReadAllTextAsync(Path.Join(checkout, name), token);
            saved.ShouldBe(original + "\n");
            Directory.Exists(prior).ShouldBeFalse();
            return;
        }

        result.IsFailure.ShouldBeTrue();
        foreach (string directory in new[] { checkout, prior })
        {
            Directory.EnumerateFiles(directory).ShouldHaveSingleItem();
            string actual = await File.ReadAllTextAsync(Path.Join(directory, name), token);
            actual.ShouldBe(original);
        }
    }
}
