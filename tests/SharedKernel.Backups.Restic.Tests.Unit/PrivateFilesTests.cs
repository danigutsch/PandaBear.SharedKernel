using System.Runtime.Versioning;

namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>Tests the access rules of the credential file on a real Windows host. No test needs elevation or leaves its temporary directory.</summary>
[SupportedOSPlatform("windows")]
[Trait(TestTraitNames.CapabilityName, "WindowsBackupTask")]
public sealed class PrivateFilesTests
{
    private static readonly byte[] Content = [1, 2, 3];

    [WindowsFact]
    public async Task A_created_file_belongs_to_the_account_alone_also_after_it_replaces_another()
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;
        using PrivateFilesScenario scenario = new();
        var target = scenario.PathOf("restic.env");
        var pending = scenario.PathOf("pending");
        await File.WriteAllTextAsync(target, "old", token);
        var before = scenario.IsPrivateFile(target);

        // Act
        scenario.Files.Create(pending, Content);
        var created = scenario.IsPrivateFile(pending);
        scenario.Files.Replace(pending, target);

        // Assert
        before.ShouldBeFalse();
        created.ShouldBeTrue();
        scenario.IsPrivateFile(target).ShouldBeTrue();
        var content = await File.ReadAllBytesAsync(target, token);
        content.ShouldBe(Content);
        pending.ShouldNotExistAsFile();
    }

    [WindowsFact]
    public async Task An_existing_file_is_not_overwritten()
    {
        // Arrange
        using PrivateFilesScenario scenario = new();
        var path = scenario.PathOf("pending");
        scenario.Files.Create(path, Content);
        Action create = () => scenario.Files.Create(path, [9]);

        // Act
        create.ShouldThrow<IOException>();

        // Assert
        var content = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken);
        content.ShouldBe(Content);
    }

    [WindowsFact]
    public void A_held_lock_excludes_a_second_one_until_it_is_released()
    {
        // Arrange
        using PrivateFilesScenario scenario = new();
        var path = scenario.PathOf("lock");
        Action second = () => scenario.Files.Lock(path).Dispose();

        // Act
        using (scenario.Files.Lock(path))
        {
            second.ShouldThrow<IOException>();
        }

        // Assert
        second();
        scenario.IsPrivateFile(path).ShouldBeTrue();
        scenario.Files.Delete(path);
        path.ShouldNotExistAsFile();
    }

    [WindowsFact]
    public void A_created_directory_belongs_to_the_account_alone()
    {
        // Arrange
        using PrivateFilesScenario scenario = new();
        var path = scenario.PathOf("restic");

        // Act
        scenario.Files.CreateDirectory(path);

        // Assert
        scenario.IsPrivateDirectory(path).ShouldBeTrue();
    }

    [WindowsFact]
    public async Task A_file_that_was_opened_up_beside_an_interrupted_one_is_written_again()
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;
        using PrivateFilesScenario scenario = new();
        var path = scenario.Task.CredentialFile;
        var pending = WindowsCredentialFile.Companions(path)[0];
        await scenario.CredentialFile.Publish(scenario.Credentials, scenario.Credentials.Encode(), token);
        scenario.Files.Create(pending, Content);
        PrivateFilesScenario.OpenUp(path);

        // Act
        await scenario.CredentialFile.Publish(scenario.Credentials, scenario.Credentials.Encode(), token);

        // Assert
        var difference = await scenario.CredentialFile.Difference(scenario.Credentials, token);
        difference.ShouldBeNull();
        scenario.IsPrivateFile(path).ShouldBeTrue();
        pending.ShouldNotExistAsFile();
    }
}
