using System.Runtime.Versioning;

namespace SharedKernel.Secrets.Tests.Unit;

/// <summary>Tests which identity files the check accepts, and that it judges only the content of a private file.</summary>
[Trait(TestTraitNames.CapabilityName, "Secrets")]
[UnsupportedOSPlatform("windows")]
public sealed class AgeIdentityFilesCheckTests
{
    [UnixFact]
    public async Task A_private_file_in_a_private_directory_passes_without_reading_it()
    {
        // Arrange
        using var scenario = IdentityFileScenario.WithIdentity();

        // Act
        var run = await scenario.Check();

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContain($"{scenario.FilePath}: private identity file", StringComparison.Ordinal);
        scenario.Age.Handed.ShouldBeEmpty();
    }

    [UnixFact]
    public async Task A_missing_file_is_a_finding()
    {
        // Arrange
        using var scenario = IdentityFileScenario.Empty();

        // Act
        var run = await scenario.Check(TestRecipients.First);

        // Assert
        scenario.ShouldHaveUnreadFinding(run, $"{scenario.FilePath}: does not exist");
    }

    [UnixTheory]
    [InlineData(UnixFileMode.GroupRead, "0640")]
    [InlineData(UnixFileMode.OtherRead, "0604")]
    public async Task A_file_that_others_can_use_is_a_finding(UnixFileMode extra, string mode)
    {
        // Arrange
        using var scenario = IdentityFileScenario.WithIdentity();
        File.SetUnixFileMode(scenario.FilePath, IdentityFileScenario.PrivateFile | extra);

        // Act
        var run = await scenario.Check(TestRecipients.First);

        // Assert
        scenario.ShouldHaveUnreadFinding(run, $"{scenario.FilePath}: mode {mode} lets others use it");
    }

    [UnixFact]
    public async Task A_directory_that_others_can_enter_is_a_finding()
    {
        // Arrange
        using var scenario = IdentityFileScenario.WithIdentity();
        File.SetUnixFileMode(scenario.DirectoryPath, IdentityFileScenario.PrivateDirectory | UnixFileMode.GroupExecute);

        // Act
        var run = await scenario.Check(TestRecipients.First);

        // Assert
        scenario.ShouldHaveUnreadFinding(run, $"{scenario.DirectoryPath}: mode 0710 lets others use it");
    }

    [UnixFact]
    public async Task A_second_name_of_the_file_is_a_finding()
    {
        // Arrange
        using var scenario = IdentityFileScenario.WithIdentity();
        File.CreateHardLink(Path.Join(scenario.Home, "copy"), scenario.FilePath);

        // Act
        var run = await scenario.Check(TestRecipients.First);

        // Assert
        scenario.ShouldHaveUnreadFinding(run, "has 2 names (hard links)");
    }

    [UnixTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_link_in_place_of_the_file_or_its_directory_is_a_finding(bool directory)
    {
        // Arrange
        using var scenario = IdentityFileScenario.WithIdentity();
        var target = Path.Join(scenario.Home, "target");
        var link = directory ? scenario.DirectoryPath : scenario.FilePath;
        Directory.Move(link, target);
        File.CreateSymbolicLink(link, target);

        // Act
        var run = await scenario.Check(TestRecipients.First);

        // Assert
        scenario.ShouldHaveUnreadFinding(run, $"{link}: is a symbolic link");
    }

    [Fact(SkipType = typeof(FifoProbe), SkipUnless = nameof(FifoProbe.CanCreateFifo), Skip = FifoProbe.UnavailableReason)]
    public async Task A_named_pipe_is_a_finding_and_is_not_waited_for()
    {
        // Arrange
        using var scenario = IdentityFileScenario.WithDirectory();
        await FifoProbe.Create(scenario.FilePath, TestContext.Current.CancellationToken);

        // Act
        var run = await scenario.Check(TestRecipients.First).WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);

        // Assert
        scenario.ShouldHaveUnreadFinding(run, "is not a regular file");
    }

    [UnixFact]
    public async Task A_file_where_the_directory_should_be_is_a_finding()
    {
        // Arrange
        using var scenario = IdentityFileScenario.WithIdentity();
        var file = scenario.FilePath;
        scenario.FilePath = Path.Join(file, "identity.txt");

        // Act
        var run = await scenario.Check(TestRecipients.First);

        // Assert
        scenario.ShouldHaveUnreadFinding(run, $"{file}: is not a directory");
    }

    [UnprivilegedUnixFact]
    public async Task A_directory_of_another_user_is_a_finding()
    {
        // Arrange
        using var scenario = IdentityFileScenario.Empty();
        scenario.FilePath = "/identity.txt";

        // Act
        var run = await scenario.Check(TestRecipients.First);

        // Assert
        scenario.ShouldHaveUnreadFinding(run, "/: belongs to another user");
    }

    [UnprivilegedUnixFact]
    public async Task A_path_through_a_closed_directory_is_no_verdict()
    {
        // Arrange
        using var scenario = IdentityFileScenario.WithDirectory();
        scenario.FilePath = Path.Join(scenario.DirectoryPath, "nested", "identity.txt");
        File.SetUnixFileMode(scenario.DirectoryPath, UnixFileMode.None);

        // Act
        var run = await scenario.Check();
        File.SetUnixFileMode(scenario.DirectoryPath, IdentityFileScenario.PrivateDirectory);

        // Assert
        run.ShouldFail(2, "could not be read");
    }

    [UnixFact]
    public async Task A_file_with_two_identities_holds_both_and_not_a_third_and_the_keys_are_erased()
    {
        // Arrange
        using var scenario = IdentityFileScenario.WithContent($"# laptop\r\n{FakeKeys.Secret}\r\n\r\n{FakeKeys.Varied}");

        // Act
        var both = await scenario.Check(TestRecipients.First, TestRecipients.Second);
        var third = await scenario.Check(TestRecipients.First, TestRecipients.Third);

        // Assert
        both.ShouldSucceed();
        third.ExitCode.ShouldBe(1);
        third.Output.ShouldContain($"holds the identity of {TestRecipients.First}", StringComparison.Ordinal);
        third.Output.ShouldContain($"does not hold the identity of {TestRecipients.Third}", StringComparison.Ordinal);
        both.ShouldNotShowAKey();
        third.ShouldNotShowAKey();
        scenario.ShouldHaveErasedIdentities(4);
    }

    [UnixTheory]
    [InlineData("")]
    [InlineData(TestRecipients.First)]
    public async Task Two_identities_in_a_file_that_must_hold_one_are_a_finding(string recipient)
    {
        // Arrange
        using var scenario = IdentityFileScenario.WithContent($"{FakeKeys.Secret}\n{FakeKeys.Varied}\n");
        string[] recipients = string.IsNullOrEmpty(recipient) ? [] : [recipient];

        // Act
        var run = await scenario.CheckSingle(recipients);

        // Assert
        run.ExitCode.ShouldBe(1);
        run.Output.ShouldContain($"{scenario.FilePath}: holds 2 different identities, but must hold exactly one", StringComparison.Ordinal);
        run.ShouldNotShowAKey();
        scenario.ShouldHaveErasedIdentities(2);
    }

    [UnixFact]
    public async Task The_same_identity_twice_is_one()
    {
        // Arrange
        using var scenario = IdentityFileScenario.WithContent($"{FakeKeys.Secret}\n# copy\n{FakeKeys.Secret}\r\n");

        // Act
        var run = await scenario.CheckSingle();

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContain($"{scenario.FilePath}: holds exactly one identity", StringComparison.Ordinal);
        run.ShouldNotShowAKey();
        scenario.ShouldHaveErasedIdentities(2);
    }

    [UnixFact]
    public async Task The_single_identity_must_be_the_one_of_the_recipient()
    {
        // Arrange
        using var scenario = IdentityFileScenario.WithIdentity();

        // Act
        var own = await scenario.CheckSingle(TestRecipients.First);
        var other = await scenario.CheckSingle(TestRecipients.Second);

        // Assert
        own.ShouldSucceed();
        other.ExitCode.ShouldBe(1);
        other.Output.ShouldContain($"does not hold the identity of {TestRecipients.Second}", StringComparison.Ordinal);
    }

    [UnixFact]
    public async Task An_empty_file_is_a_finding_only_when_a_single_identity_is_required()
    {
        // Arrange
        using var scenario = IdentityFileScenario.WithContent(string.Empty);

        // Act
        var plain = await scenario.Check(TestRecipients.First);
        var single = await scenario.CheckSingle(TestRecipients.First);

        // Assert
        plain.ShouldFail(2, "16 KiB");
        scenario.ShouldHaveUnreadFinding(single, $"does not hold the identity of {TestRecipients.First}");
    }

    [UnixTheory]
    [InlineData("")]
    [InlineData("# laptop\n")]
    public async Task A_file_without_an_identity_does_not_hold_a_single_one(string content)
    {
        // Arrange
        using var scenario = IdentityFileScenario.WithContent(content);

        // Act
        var run = await scenario.CheckSingle();

        // Assert
        scenario.ShouldHaveUnreadFinding(run, "holds 0 different identities, but must hold exactly one");
    }

    [UnixTheory]
    [InlineData("AGE-PLUGIN-YUBIKEY-1QQQQQQQQQQQ\n", "not a native age identity", 0)]
    [InlineData("AGE-SECRET-KEY-1QQQQTRUNCATED\n", "not one identity", 1)]
    public async Task Content_that_cannot_be_judged_is_no_verdict_and_not_shown(string content, string problem, int handed)
    {
        // Arrange
        using var scenario = IdentityFileScenario.WithContent(content);

        // Act
        var run = await scenario.Check(TestRecipients.First);

        // Assert
        run.ShouldFail(2, problem);
        run.ShouldNotShowAKey();
        scenario.ShouldHaveErasedIdentities(handed);
    }

    [UnixFact]
    public async Task A_file_that_is_too_large_is_no_verdict()
    {
        // Arrange
        using var scenario = IdentityFileScenario.WithContent(new string('#', 16 * 1024) + "\n" + FakeKeys.Secret);

        // Act
        var run = await scenario.Check(TestRecipients.First);

        // Assert
        run.ShouldFail(2, "16 KiB");
        scenario.Age.Handed.ShouldBeEmpty();
    }

    [UnixFact]
    public async Task A_file_that_others_can_use_since_the_first_check_is_not_read()
    {
        // Arrange
        using var scenario = IdentityFileScenario.WithIdentity();
        scenario.WhenAgeIsFound = () => File.SetUnixFileMode(scenario.FilePath, IdentityFileScenario.PrivateFile | UnixFileMode.GroupRead);

        // Act
        var run = await scenario.Check(TestRecipients.First);

        // Assert
        run.ShouldFail(2, "mode 0640 lets others use it");
        scenario.Age.Handed.ShouldBeEmpty();
    }

    [UnixFact]
    public async Task A_missing_program_a_key_as_path_and_a_key_as_recipient_are_refused()
    {
        // Arrange
        using var scenario = IdentityFileScenario.WithIdentity();
        scenario.WhenAgeIsFound = static () => throw new InvalidOperationException("age-keygen was not found.");

        // Act
        var program = await scenario.Check(TestRecipients.First);
        var recipient = await scenario.Check(FakeKeys.Secret);
        scenario.FilePath = FakeKeys.Secret;
        var path = await scenario.Check();

        // Assert
        program.ShouldFail(2, "age-keygen was not found.");
        recipient.ShouldFail(2, "private age identity");
        path.ShouldFail(2, "never the key itself");
        recipient.ShouldNotShowAKey();
        path.ShouldNotShowAKey();
    }
}
