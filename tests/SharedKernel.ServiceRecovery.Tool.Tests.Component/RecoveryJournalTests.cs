namespace SharedKernel.ServiceRecovery.Tool.Tests.Component;

/// <summary>Checks durable source reservations and target journal ownership before any native mutation.</summary>
public sealed class RecoveryJournalTests
{
    [Theory]
    [InlineData("f")]
    [InlineData("t")]
    public async Task A_new_target_has_no_interrupted_installation(string table)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var scenario = new ScriptedDocker(root.Path, table, "absent");
        var target = scenario.Instance();

        // Act
        var journal = await RestoreJournal.Find(target, new string('b', 64), TestContext.Current.CancellationToken);

        // Assert
        journal.ShouldBeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData("wrong-operation")]
    [InlineData("67f9834b1f024be2a7de9741a3b54a95:original-archive")]
    public async Task An_interrupted_installation_rejects_an_invalid_or_unrelated_archive(string row)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var scenario = new ScriptedDocker(root.Path, "t", row);
        var target = scenario.Instance();

        // Act
        Func<Task> read = async () => await RestoreJournal.Find(target, new string('a', 64), TestContext.Current.CancellationToken);

        // Assert
        await read.ShouldThrow<RecoveryException>();
        scenario.Requests.Count.ShouldBe(2);
    }

    [Fact]
    public async Task Reopens_the_original_operation_and_keeps_database_names_and_lease_identity_stable()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        const string operation = "67f9834b1f024be2a7de9741a3b54a95";
        var digest = new string('d', 64);
        var scenario = new ScriptedDocker(root.Path, "t", operation + ":" + digest, "t", "", "");
        var target = scenario.Instance();
        var ct = TestContext.Current.CancellationToken;

        // Act
        var journal = await RestoreJournal.Find(target, digest, ct);

        // Assert
        var owned = journal.ShouldNotBeNull();
        var swapped = await owned.IsSwapped(ct);
        await owned.Swap(owned.Staged, owned.Original, ct);
        await owned.Finish(ct);

        swapped.ShouldBeTrue();
        owned.Staged.ShouldBe("restore_" + operation);
        owned.Original.ShouldBe("original_" + operation);
        scenario.Requests[^2].Arguments[^1].ShouldContain("COMMIT", StringComparison.Ordinal);
        scenario.Requests[^1].Arguments[^1].ShouldContain(digest, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("true", "f", "digest")]
    [InlineData("false", "t", "digest")]
    [InlineData("false", "f", "other")]
    public async Task Refuses_a_running_writer_open_database_or_different_archive(string running, string connections, string archive)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var scenario = new ScriptedDocker(root.Path, running, connections, archive);
        var target = scenario.Instance();

        // Act
        Func<Task> verify = async () => await RecoveryFence.Verify(target, "digest", TestContext.Current.CancellationToken);

        // Assert
        await verify.ShouldThrow<RecoveryException>();
    }

    [Fact]
    public async Task Verifies_a_stopped_writer_disabled_connections_and_matching_ciphertext()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var scenario = new ScriptedDocker(root.Path, "false", "f", "digest");

        // Act
        var target = scenario.Instance();

        // Assert
        await RecoveryFence.Verify(target, "digest", TestContext.Current.CancellationToken);

        scenario.Requests.Count.ShouldBe(3);
    }

    [Fact]
    public async Task A_sealed_capture_checks_the_ciphertext_before_fencing_the_source()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var scenario = new ScriptedDocker(root.Path);
        var instance = scenario.Instance();
        var output = Path.Join(root.Path, "archive.age");
        var journal = new CaptureJournal(instance, output, true, Guid.NewGuid().ToString("N"), new string('b', 64));
        await File.WriteAllTextAsync(journal.Pending, "replaced ciphertext", TestContext.Current.CancellationToken);

        // Act
        Func<Task> publish = async () => await journal.Publish(TestContext.Current.CancellationToken);

        // Assert
        await publish.ShouldThrow<RecoveryException>();
        File.Exists(output).ShouldBeFalse();
        scenario.Requests.ShouldBeEmpty();
    }
}
