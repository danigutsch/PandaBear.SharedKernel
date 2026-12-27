using System.Runtime.Versioning;
using static SharedKernel.Workstation.Tests.Unit.PrivateScenario;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests when a receipt says that nothing has to be delivered, and that it tells nothing about a value.</summary>
[Trait(TestTraitNames.CapabilityName, "PrivateFiles")]
[UnsupportedOSPlatform("windows")]
public sealed class PrivateReceiptTests
{
    [UnixFact]
    public async Task A_receipt_covers_only_its_own_revision_and_declaration()
    {
        // Arrange
        using PrivateScenario scenario = new();
        var before = await scenario.IsDelivered(Revision, Raw);

        // Act
        _ = await StepRun.Apply(scenario.Step(Raw));
        var same = await scenario.IsDelivered(Revision, Raw);
        var otherRevision = await scenario.IsDelivered("revision-2", Raw);
        var otherMember = await scenario.IsDelivered(Revision, new PrivateFile(Raw.Target, "raw", "service.other"));

        // Assert
        before.ShouldBeFalse();
        same.ShouldBeTrue();
        otherRevision.ShouldBeFalse();
        otherMember.ShouldBeFalse();
    }

    [UnixTheory]
    [InlineData("edited")]
    [InlineData("removed")]
    [InlineData("link")]
    [InlineData("directory")]
    public async Task A_delivered_file_that_changed_needs_the_document_again(string change)
    {
        // Arrange
        using PrivateScenario scenario = new();
        _ = await StepRun.Apply(scenario.Step(Raw));
        var path = scenario.Home.PathOf(Raw.Target);
        switch (change)
        {
            case "edited":
                await File.WriteAllTextAsync(path, Secret, TestContext.Current.CancellationToken);
                File.SetLastWriteTimeUtc(path, new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
                break;
            case "removed":
                File.Delete(path);
                break;
            case "link":
                File.Move(path, path + ".moved");
                File.CreateSymbolicLink(path, path + ".moved");
                break;
            default:
                Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);
                break;
        }

        // Act
        var isDelivered = await scenario.IsDelivered(Revision, Raw);

        // Assert
        isDelivered.ShouldBeFalse();
    }

    [UnixFact]
    public async Task A_file_that_was_rewritten_in_place_with_its_old_time_needs_the_document_again()
    {
        // Arrange
        using PrivateScenario scenario = new();
        _ = await StepRun.Apply(scenario.Step(Raw));

        // Act
        await RewriteWithOldTime(scenario.Home.PathOf(Raw.Target), "disposable-value-0000");
        var isDelivered = await scenario.IsDelivered(Revision, Raw);

        // Assert
        isDelivered.ShouldBeFalse();
    }

    [UnixFact]
    public async Task Content_that_was_read_from_another_file_is_not_delivered_when_the_right_file_is_back()
    {
        // Arrange
        using PrivateScenario scenario = new();
        _ = await StepRun.Apply(scenario.Step(Raw));
        var directory = Path.GetDirectoryName(scenario.Home.PathOf(Raw.Target))!;
        Directory.Move(directory, directory + ".delivered");
        scenario.Home.WithInstalled(Raw.Target, "other.example.test", HomeFileModes.OwnerOnly);
        var other = await AgentHost.Read(scenario.Home.Home, Raw.Target, TestContext.Current.CancellationToken);
        Directory.Move(directory, directory + ".other");
        Directory.Move(directory + ".delivered", directory);

        // Act
        var isUnchanged = await PrivateFilesStep.IsUnchanged(Declaration(Raw), scenario.Home.Home, Raw.Target, other.ShouldNotBeNull(), TestContext.Current.CancellationToken);

        // Assert
        isUnchanged.ShouldBeFalse();
    }

    [UnixFact]
    public async Task A_signing_key_that_appears_ends_a_delivery()
    {
        // Arrange
        using PrivateScenario scenario = new();
        PrivateFile identity = new(".config/git/identity", "git-identity", "git", signingKeys: ["~/.ssh/first.pub", "~/.ssh/second.pub"]);
        _ = await StepRun.Apply(scenario.Step(identity));
        var before = await scenario.IsDelivered(Revision, identity);

        // Act
        scenario.Home.WithInstalled(".ssh/first.pub", "disposable");
        var after = await scenario.IsDelivered(Revision, identity);
        _ = await StepRun.Apply(scenario.Step(identity));
        var again = await scenario.IsDelivered(Revision, identity);

        // Assert
        before.ShouldBeTrue();
        after.ShouldBeFalse();
        again.ShouldBeTrue();
        scenario.Home.Installed(identity.Target).ShouldContain("signingkey = ~/.ssh/first.pub", StringComparison.Ordinal);
    }

    [UnixFact]
    public async Task A_signing_key_of_the_document_does_not_depend_on_the_host()
    {
        // Arrange
        using PrivateScenario scenario = new();
        const string document = """{ "git": { "name": "Example", "email": "one@example.invalid", "signingKey": "~/.ssh/own.pub" } }""";
        PrivateFile identity = new(".config/git/identity", "git-identity", "git", signingKeys: ["~/.ssh/first.pub", "~/.ssh/second.pub"]);
        _ = await StepRun.Apply(scenario.Step(document, Revision, identity));

        // Act
        scenario.Home.WithInstalled(".ssh/first.pub", "disposable");
        var isDelivered = await scenario.IsDelivered(Revision, identity);

        // Assert
        isDelivered.ShouldBeTrue();
        await StepRun.ShouldBeSatisfied(scenario.Step(document, Revision, identity));
        scenario.Home.Installed(Receipt).ShouldNotContain(".pub", StringComparison.Ordinal);
    }

    [UnixTheory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("{\"files\":1}")]
    public async Task A_damaged_receipt_covers_nothing(string content)
    {
        // Arrange
        using PrivateScenario scenario = new();
        _ = await StepRun.Apply(scenario.Step(Raw));
        scenario.Home.WithInstalled(Receipt, content);

        // Act
        var isDelivered = await scenario.IsDelivered(Revision, Raw);

        // Assert
        isDelivered.ShouldBeFalse();
    }

    [UnixFact]
    public async Task Values_that_differ_leave_receipts_that_differ_only_in_the_files_themselves()
    {
        // Arrange
        using PrivateScenario scenario = new();
        List<string> receipts = [];

        // Act
        foreach (var token in (string[])["1", "a much longer disposable value"])
        {
            _ = await StepRun.Apply(scenario.Step(Document(token), Revision, Raw));
            var status = IO.UnixFileStatus.ReadPath(scenario.Home.PathOf(Raw.Target));
            var written = File.GetLastWriteTimeUtc(scenario.Home.PathOf(Raw.Target)).Ticks;
            receipts.Add(scenario.Home.Installed(Receipt).Replace(FormattableString.Invariant($"{status.Inode:x}.{written:x}.{status.ChangeTime.UtcTicks:x}"), "identity", StringComparison.Ordinal));
        }

        // Assert
        receipts[1].ShouldBe(receipts[0]);
        receipts[0].ShouldContain($"\"files\":{{\"{Raw.Target}\":\"identity\"}}", StringComparison.Ordinal);
    }

    [UnixTheory]
    [InlineData(UnixFileMode.GroupWrite)]
    [InlineData(UnixFileMode.OtherWrite)]
    public async Task A_receipt_that_others_can_write_is_written_once_more(UnixFileMode added)
    {
        // Arrange
        using PrivateScenario scenario = new();
        _ = await StepRun.Apply(scenario.Step(Raw));
        File.SetUnixFileMode(scenario.Home.PathOf(Receipt), HomeFileModes.OwnerOnly | added);

        // Act
        var before = await scenario.IsDelivered(Revision, Raw);
        var report = await StepRun.Apply(scenario.Step(Raw));
        var after = await scenario.IsDelivered(Revision, Raw);

        // Assert
        before.ShouldBeFalse();
        report.Steps[0].Observed.Descriptions().ShouldBe([$"record the delivery in {Receipt}"]);
        report.IsComplete.ShouldBeTrue(report.Failure());
        after.ShouldBeTrue();
        scenario.Home.ModeOf(Receipt).ShouldBe(HomeFileModes.OwnerOnly);
        await StepRun.ShouldBeSatisfied(scenario.Step(Raw));
    }

    [UnixFact]
    public async Task Without_a_revision_nothing_is_recorded()
    {
        // Arrange
        using PrivateScenario scenario = new();

        // Act
        _ = await StepRun.Apply(scenario.Step(Document(Secret), null, Raw));

        // Assert
        File.Exists(scenario.Home.PathOf(Receipt)).ShouldBeFalse();
        await StepRun.ShouldBeSatisfied(scenario.Step(Document(Secret), null, Raw));
    }

    [UnixFact]
    public async Task A_delivery_that_could_not_write_a_file_records_nothing()
    {
        // Arrange
        using PrivateScenario scenario = new();
        var path = scenario.Home.PathOf(Raw.Target);
        var isFirst = true;

        // Act
        var report = await StepRun.Apply(new InterferingStep(scenario.Step(Raw), () =>
        {
            if (isFirst)
            {
                Directory.CreateDirectory(path);
                isFirst = false;
            }
        }));

        // Assert
        report.IsComplete.ShouldBeFalse();
        File.Exists(scenario.Home.PathOf(Receipt)).ShouldBeFalse();
    }

    [Theory]
    [InlineData("")]
    [InlineData("-x")]
    [InlineData("a b")]
    public void A_revision_that_is_no_plain_word_is_refused(string revision)
    {
        // Arrange
        using PrivateScenario scenario = new();
        Action create = () => _ = scenario.Step(Document(Secret), revision, Raw);

        // Act, Assert
        create.ShouldThrow<ArgumentException>().Message.ShouldStartWith("The revision must have 1 to 128", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("../a", "raw", "a", null, null, "files[0].target must be a path")]
    [InlineData("a\\b", "raw", "a", null, null, "files[0].target must be a path")]
    [InlineData("a", "text", "a", null, null, "files[0].format must be raw, git-identity, or json-member.")]
    [InlineData("a", "raw", "a..b", null, null, "files[0].member must be names")]
    [InlineData("a", "json-member", "a", null, null, "files[0].name must be the member")]
    [InlineData("a", "raw", "a", "b", null, "files[0].name must be the member")]
    [InlineData("a", "raw", "a", null, "~/a.pub", "files[0].signingKeys is only possible")]
    [InlineData("a", "git-identity", "a", null, "/a.pub", "files[0].signingKeys[0] must be a path")]
    [InlineData("a/b", "raw", "a", null, null, "files names a/b as a target and as the directory of a/b/receipt.")]
    [InlineData(".ssh/config", "raw", "a", null, null, "files names the target .ssh/config, which belongs")]
    public void A_file_that_is_not_usable_is_refused(string target, string format, string member, string? name, string? key, string expected)
    {
        // Arrange
        PrivateFilesDeclaration declaration = new("a/b/receipt", [new PrivateFile(target, format, member, name, key is null ? null : [key])]);

        // Act
        var problem = declaration.Problem;

        // Assert
        problem.ShouldNotBeNull().ShouldStartWith(expected, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("raw", null, "target")]
    [InlineData("json-member", "token", "target")]
    [InlineData("json-member", "other", "Target")]
    public void Two_files_with_one_target_must_be_different_members(string format, string? name, string target)
    {
        // Arrange
        PrivateFilesDeclaration declaration = new("receipt", [new PrivateFile("target", "json-member", "a", "token"), new PrivateFile(target, format, "b", name)]);

        // Act
        var problem = declaration.Problem;

        // Assert
        problem.ShouldNotBeNull().ShouldStartWith("files names the target target more than once, which needs", StringComparison.Ordinal);
    }

    [Fact]
    public void A_declaration_needs_a_receipt_path_and_a_file()
    {
        // Arrange
        PrivateFilesDeclaration[] declarations = [new("/receipt", [Raw]), new("receipt", []), new("receipt", [null!])];

        // Act
        var problems = declarations.Select(static declaration => declaration.Problem).ToArray();

        // Assert
        problems[0].ShouldNotBeNull().ShouldStartWith("receipt must be a path", StringComparison.Ordinal);
        problems[1].ShouldBe("files must have at least one file.");
        problems[2].ShouldBe("files[0].target is missing.");
    }
}
