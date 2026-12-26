using System.Runtime.Versioning;
using System.Text;

namespace SharedKernel.Secrets.Tests.Unit;

/// <summary>Tests that an identity is restored only to a new private file, and only when it is the expected one.</summary>
[Trait(TestTraitNames.CapabilityName, "Secrets")]
[UnsupportedOSPlatform("windows")]
public sealed class AgeIdentityFilesRestoreTests
{
    [UnixFact]
    public async Task Without_force_it_previews_and_opens_no_input()
    {
        // Arrange
        using var scenario = IdentityFileScenario.Empty();

        // Act
        var run = await scenario.Restore(FakeKeys.Secret, force: false);

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContain($"Preview: would write the identity from standard input to {scenario.FilePath}", StringComparison.Ordinal);
        scenario.InputOpened.ShouldBeFalse();
        scenario.ShouldHaveNothingWritten();
    }

    [UnixTheory]
    [InlineData(null)]
    [InlineData(TestRecipients.First)]
    public async Task The_identity_is_written_verbatim_and_privately_and_its_buffer_is_erased(string? recipient)
    {
        // Arrange
        using var scenario = IdentityFileScenario.Empty();
        const string note = "# restored\r\n" + FakeKeys.Secret + "\n";

        // Act
        var run = await scenario.Restore(note, recipient);

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContain($"Public recipient: {TestRecipients.First}", StringComparison.Ordinal);
        run.ShouldNotShowAKey();
        var written = await File.ReadAllTextAsync(scenario.FilePath, TestContext.Current.CancellationToken);
        written.ShouldBe(note);
        File.GetUnixFileMode(scenario.FilePath).ShouldBe(IdentityFileScenario.PrivateFile);
        File.GetUnixFileMode(scenario.DirectoryPath).ShouldBe(IdentityFileScenario.PrivateDirectory);
        Directory.EnumerateFileSystemEntries(scenario.DirectoryPath).ShouldHaveSingleItem();
        scenario.ShouldHaveErasedIdentities(1);
    }

    [UnixFact]
    public async Task An_existing_file_is_kept_and_no_input_is_opened()
    {
        // Arrange
        using var scenario = IdentityFileScenario.WithContent("existing");

        // Act
        var run = await scenario.Restore(FakeKeys.Secret);

        // Assert
        run.ShouldFail(AgeIdentityFiles.AlreadyExists, "already exists; it is never overwritten");
        var kept = await File.ReadAllTextAsync(scenario.FilePath, TestContext.Current.CancellationToken);
        kept.ShouldBe("existing");
        scenario.InputOpened.ShouldBeFalse();
    }

    [UnixFact]
    public async Task A_file_that_appears_while_the_identity_is_checked_is_kept()
    {
        // Arrange
        using var scenario = IdentityFileScenario.WithDirectory();
        scenario.Age.WhileReading = () => File.WriteAllText(scenario.FilePath, "winner");

        // Act
        var run = await scenario.Restore(FakeKeys.Secret);

        // Assert
        run.ShouldFail(AgeIdentityFiles.AlreadyExists, "already exists; it is never overwritten");
        var kept = await File.ReadAllTextAsync(scenario.FilePath, TestContext.Current.CancellationToken);
        kept.ShouldBe("winner");
        Directory.EnumerateFileSystemEntries(scenario.DirectoryPath).ShouldHaveSingleItem();
        scenario.ShouldHaveErasedIdentities(1);
    }

    [UnixTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_dangling_link_at_the_destination_is_not_followed_whenever_it_appears(bool late)
    {
        // Arrange
        using var scenario = IdentityFileScenario.WithDirectory();
        var target = Path.Join(scenario.Home, "target");
        if (late)
        {
            scenario.Age.WhileReading = () => File.CreateSymbolicLink(scenario.FilePath, target);
        }
        else
        {
            File.CreateSymbolicLink(scenario.FilePath, target);
        }

        // Act
        var run = await scenario.Restore(FakeKeys.Secret);

        // Assert
        run.ShouldFail(AgeIdentityFiles.AlreadyExists, "already exists; it is never overwritten");
        target.ShouldNotExistAsFile();
        Directory.EnumerateFileSystemEntries(scenario.DirectoryPath).ShouldHaveSingleItem();
    }

    [UnixFact]
    public async Task A_link_on_the_way_to_the_destination_is_refused()
    {
        // Arrange
        using var scenario = IdentityFileScenario.Empty();
        var target = Directory.CreateDirectory(Path.Join(scenario.Home, "target"), IdentityFileScenario.PrivateDirectory).FullName;
        Directory.CreateSymbolicLink(scenario.DirectoryPath, target);

        // Act
        var run = await scenario.Restore(FakeKeys.Secret);

        // Assert
        run.ShouldFail(2, $"{scenario.DirectoryPath}: is a symbolic link");
        Directory.EnumerateFileSystemEntries(target).ShouldBeEmpty();
        scenario.InputOpened.ShouldBeFalse();
    }

    [UnixFact]
    public async Task A_directory_that_others_can_enter_is_refused_and_keeps_its_mode()
    {
        // Arrange
        using var scenario = IdentityFileScenario.WithDirectory();
        const UnixFileMode shared = IdentityFileScenario.PrivateDirectory | UnixFileMode.GroupRead | UnixFileMode.GroupExecute;
        File.SetUnixFileMode(scenario.DirectoryPath, shared);

        // Act
        var run = await scenario.Restore(FakeKeys.Secret);

        // Assert
        run.ShouldFail(2, $"{scenario.DirectoryPath}: mode 0750 lets others use it");
        File.GetUnixFileMode(scenario.DirectoryPath).ShouldBe(shared);
        Directory.EnumerateFileSystemEntries(scenario.DirectoryPath).ShouldBeEmpty();
    }

    [UnixTheory]
    [InlineData(FakeKeys.Secret, TestRecipients.Second, 1, "not the identity of " + TestRecipients.Second)]
    [InlineData("AGE-SECRET-KEY-1QQQQTRUNCATED\n", null, 2, "not one identity")]
    [InlineData(FakeKeys.Secret + "\n" + FakeKeys.Varied, null, 2, "not one identity")]
    public async Task An_unexpected_or_malformed_identity_is_not_written_and_not_shown(string input, string? recipient, int exitCode, string problem)
    {
        // Arrange
        using var scenario = IdentityFileScenario.Empty();

        // Act
        var run = await scenario.Restore(input, recipient);

        // Assert
        run.ShouldFail(exitCode, problem);
        run.ShouldNotShowAKey();
        scenario.ShouldHaveNothingWritten();
        scenario.ShouldHaveErasedIdentities(1);
    }

    [UnixFact]
    public async Task Input_that_is_empty_too_large_or_not_text_is_refused_before_it_is_read_as_an_identity()
    {
        // Arrange
        using var scenario = IdentityFileScenario.Empty();
        byte[] undecodable = [(byte)'#', 0xFF, (byte)'\n', .. Encoding.UTF8.GetBytes(FakeKeys.Secret)];

        // Act
        var empty = await scenario.Restore(string.Empty);
        var large = await scenario.Restore(FakeKeys.Secret + "\n" + new string('#', 16 * 1024));
        var binary = await scenario.Restore(undecodable);

        // Assert
        empty.ShouldFail(2, "between 1 byte and 16 KiB");
        large.ShouldFail(2, "between 1 byte and 16 KiB");
        binary.ShouldFail(2, "UTF-8");
        scenario.Age.Handed.ShouldBeEmpty();
        scenario.ShouldHaveNothingWritten();
    }
}
