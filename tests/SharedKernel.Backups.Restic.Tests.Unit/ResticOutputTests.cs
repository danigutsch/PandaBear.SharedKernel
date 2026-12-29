namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>Tests what the report takes from the output of restic.</summary>
[Trait(TestTraitNames.CapabilityName, "WindowsBackupWorker")]
public sealed class ResticOutputTests
{
    [Fact]
    public async Task The_line_with_which_restic_exits_counts_when_it_is_the_only_error()
    {
        // Act
        var restic = await ResticOutputText.Read(error: """{"message_type":"exit_error","code":12,"message":"wrong password"}""");

        // Assert
        restic.Errors.ShouldBe(1);
        restic.Kinds.ShouldBe([new BackupReportKind("wrong password", 1)]);
    }

    [Theory]
    [InlineData("plain text")]
    [InlineData("[1]")]
    [InlineData("""{"message_type":"other"}""")]
    [InlineData("""{"error":"text"}""")]
    [InlineData("""{"error":{}}""")]
    [InlineData("""{"error":{"message":1}}""")]
    [InlineData("""{"message_type":1}""")]
    [InlineData("""{"message_type":"exit_error"}""")]
    [InlineData("""{"message_type":"exit_error","message":1}""")]
    public async Task A_line_that_is_no_error_object_is_its_own_message(string line)
    {
        // Act
        var restic = await ResticOutputText.Read(error: line);

        // Assert
        restic.Kinds.ShouldBe([new BackupReportKind(line, 1)]);
        restic.Paths.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("""{"error":{"message":"a problem"}}""")]
    [InlineData("""{"error":{"message":"a problem"},"item":1}""")]
    [InlineData("""{"error":{"message":"a problem"},"item":""}""")]
    public async Task An_error_without_a_path_counts_every_time(string line)
    {
        // Act
        var restic = await ResticOutputText.Read(error: $"{line}\n\n{line}\n");

        // Assert
        restic.Kinds.ShouldBe([new BackupReportKind("a problem", 2)]);
        restic.Paths.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_long_message_is_shortened()
    {
        // Act
        var restic = await ResticOutputText.Read(error: new string('a', 301));

        // Assert
        restic.Kinds.ShouldBe([new BackupReportKind(new string('a', 300), 1)]);
    }

    [Fact]
    public async Task The_kinds_and_the_paths_are_limited_and_the_count_is_not()
    {
        // Arrange
        var lines = Enumerable.Range(0, 60).Select(static index => $$$"""{"error":{"message":"problem {{{index}}}"},"item":"/file{{{index}}}"}""");

        // Act
        var restic = await ResticOutputText.Read(error: string.Join('\n', lines));

        // Assert
        restic.Errors.ShouldBe(60);
        restic.Kinds.Count.ShouldBe(20);
        restic.Paths.Count.ShouldBe(50);
    }

    [Fact]
    public async Task The_snapshot_comes_from_the_summary()
    {
        // Act
        var restic = await ResticOutputText.Read(output: """
            {"message_type":"status","snapshot_id":"other"}
            {"message_type":"summary","snapshot_id":"0123abcd"}
            not json
            """);

        // Assert
        restic.Snapshot.ShouldBe("0123abcd");
        restic.Errors.ShouldBe(0);
    }
}
