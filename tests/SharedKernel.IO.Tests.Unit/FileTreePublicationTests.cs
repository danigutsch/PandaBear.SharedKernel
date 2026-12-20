using System.Runtime.Versioning;

namespace SharedKernel.IO.Tests.Unit;

/// <summary>Exercises creation, exclusive publication and recovery of a staged directory.</summary>
public sealed class FileTreePublicationTests : IDisposable
{
    private readonly TemporaryDirectory _directory = new();

    /// <inheritdoc />
    public void Dispose() => _directory.Dispose();

    [Fact]
    public async Task Private_tree_is_complete_before_publication_and_keeps_its_identity_on_repeat()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var target = Path.Join(_directory.Path, "seed");
        var check = Path.Join(target, "private", "receipt");
        var created = await FileTree.CreateIfAbsent(target, async (stage, token) =>
        {
            Directory.Exists(target).ShouldBeFalse();
            if (!OperatingSystem.IsWindows())
            {
                File.GetUnixFileMode(stage).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }

            Directory.CreateDirectory(Path.Join(stage, "private"));
            await File.WriteAllTextAsync(Path.Join(stage, "private", "receipt"), "first", token);
        }, ct);

        var before = await File.ReadAllTextAsync(check, ct);
        var repeated = await FileTree.CreateIfAbsent(target, (_, _) => throw new InvalidOperationException(), ct);

        // Act
        var after = await File.ReadAllTextAsync(check, ct);

        // Assert
        created.ShouldBeTrue();
        before.ShouldBe("first");
        repeated.ShouldBeFalse();
        after.ShouldBe(before);
    }

    [Fact]
    public async Task A_new_empty_directory_at_the_destination_survives_publication()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var target = Path.Join(_directory.Path, "deployment");

        // Act
        var published = await FileTree.CreateIfAbsent(target, async (stage, token) =>
        {
            await File.WriteAllTextAsync(Path.Join(stage, "record"), "candidate", token);
            Directory.CreateDirectory(target);
        }, ct);

        // Assert
        published.ShouldBeFalse();
        Directory.GetFileSystemEntries(target).ShouldBeEmpty();
    }

    [Fact]
    public async Task Cancellation_and_callback_failure_release_only_the_pending_tree()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var target = Path.Join(_directory.Path, "seed");
        var kept = Path.Join(_directory.Path, "operator");
        Directory.CreateDirectory(kept);
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(ct);
        string? pending = null;

        // Act
        Func<Task> cancelled = async () => await FileTree.CreateIfAbsent(target, async (stage, token) =>
        {
            pending = stage;
            await File.WriteAllTextAsync(Path.Join(stage, "partial"), "cancelled", token);
            await cancel.CancelAsync();
        }, cancel.Token);

        // Assert
        await cancelled.ShouldThrow<OperationCanceledException>();
        Directory.Exists(pending).ShouldBeFalse();
        Directory.Exists(target).ShouldBeFalse();
        Func<Task> failed = async () => await FileTree.CreateIfAbsent(target, (_, _) => throw new InvalidDataException(), ct);
        await failed.ShouldThrow<InvalidDataException>();
        var retried = await FileTree.CreateIfAbsent(target, async (stage, token) => await File.WriteAllTextAsync(Path.Join(stage, "new"), "verified", token), ct);
        var receipt = await File.ReadAllTextAsync(Path.Join(target, "new"), ct);
        retried.ShouldBeTrue();
        receipt.ShouldBe("verified");
        Directory.Exists(kept).ShouldBeTrue();
    }

    [Fact]
    public async Task A_retry_only_reclaims_work_registered_to_its_target()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var target = Path.Join(_directory.Path, "first");
        var other = Path.Join(_directory.Path, "second");
        string? pending = null;

        // Act
        Func<Task> failed = async () => await FileTree.CreateIfAbsent(target, (stage, _) =>
        {
            pending = stage;
            throw new IOException();
        }, ct);

        // Assert
        await failed.ShouldThrow<IOException>();
        var interrupted = pending.ShouldNotBeNull();
        Directory.CreateDirectory(interrupted);
        await File.WriteAllTextAsync(Path.Join(interrupted, "unfinished"), "retained", ct);
        var independent = await FileTree.CreateIfAbsent(other, (_, _) => Task.CompletedTask, ct);
        var untouched = await File.ReadAllTextAsync(Path.Join(interrupted, "unfinished"), ct);
        independent.ShouldBeTrue();
        untouched.ShouldBe("retained");
        var retried = await FileTree.CreateIfAbsent(target, (stage, _) =>
        {
            Directory.GetFileSystemEntries(stage).ShouldBeEmpty();
            return Task.CompletedTask;
        }, ct);
        retried.ShouldBeTrue();
        Directory.Exists(interrupted).ShouldBeFalse();
    }

    [Fact]
    public async Task Overlapping_writers_cannot_clear_a_live_generation()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var target = Path.Join(_directory.Path, "artifacts");
        var published = await FileTree.CreateIfAbsent(target, async (stage, token) =>
        {
            var receipt = Path.Join(stage, "owned");
            await File.WriteAllTextAsync(receipt, "retained", token);
            Func<Task> competitor = async () => await FileTree.CreateIfAbsent(target, (_, _) => Task.CompletedTask, token);
            await competitor.ShouldThrow<IOException>();
            var kept = await File.ReadAllTextAsync(receipt, token);
            kept.ShouldBe("retained");
        }, ct);

        // Act
        var installed = await File.ReadAllTextAsync(Path.Join(target, "owned"), ct);

        // Assert
        published.ShouldBeTrue();
        installed.ShouldBe("retained");
    }

    [Fact]
    public async Task Competing_first_publishers_leave_exactly_one_complete_generation()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var target = Path.Join(_directory.Path, "deployment");
        var receipt = Path.Join(target, "receipt");
        const int candidates = 8;
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var attempts = Enumerable.Range(0, candidates).Select(async index =>
        {
            await start.Task.WaitAsync(ct);
            var candidate = $"candidate-{index}";
            var published = false;
            var error = await Record.ExceptionAsync(async () =>
            {
                published = await FileTree.CreateIfAbsent(target, async (stage, token) =>
                {
                    await File.WriteAllTextAsync(Path.Join(stage, "identity"), candidate, token);
                    await File.WriteAllTextAsync(Path.Join(stage, "receipt"), candidate, token);
                }, ct);
            });
            return (Candidate: candidate, Published: published, Error: error);
        }).ToArray();

        start.SetResult();

        // Act
        var completed = await Task.WhenAll(attempts);

        // Assert
        completed.Where(attempt => attempt.Error != null).ShouldAllSatisfy(attempt => attempt.Error.ShouldBeOfType<IOException>());
        var winner = completed.Where(attempt => attempt.Published).ShouldHaveSingleItem().Candidate;
        var identity = await File.ReadAllTextAsync(Path.Join(target, "identity"), ct);
        var contents = await File.ReadAllTextAsync(receipt, ct);
        identity.ShouldBe(winner);
        contents.ShouldBe(winner);
        Directory.GetDirectories(_directory.Path).ShouldHaveSingleItem().ShouldBe(target);
    }

    [UnixFact]
    public async Task A_link_at_the_generation_path_preserves_the_linked_directory_on_retry()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var target = Path.Join(_directory.Path, "deployment");
        var foreign = Directory.CreateDirectory(Path.Join(_directory.Path, "existing")).FullName;
        var file = Path.Join(foreign, "receipt");
        await File.WriteAllTextAsync(file, "retained", ct);
        string? pending = null;

        // Act
        Func<Task> replaced = async () => await FileTree.CreateIfAbsent(target, (stage, _) =>
        {
            pending = stage;
            Directory.Delete(stage);
            Directory.CreateSymbolicLink(stage, foreign);
            return Task.CompletedTask;
        }, ct);

        // Assert
        await replaced.ShouldThrow<IOException>();
        Func<Task> retry = async () => await FileTree.CreateIfAbsent(target, (_, _) => Task.CompletedTask, ct);
        await retry.ShouldThrow<IOException>();
        var contents = await File.ReadAllTextAsync(file, ct);
        contents.ShouldBe("retained");
        new DirectoryInfo(pending.ShouldNotBeNull()).LinkTarget.ShouldBe(foreign);
        Directory.Exists(target).ShouldBeFalse();
    }

    [Fact]
    public async Task Damaged_identity_leaves_the_reserved_generation_untouched()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var target = Path.Join(_directory.Path, "product");
        string? working = null;

        // Act
        Func<Task> failed = async () => await FileTree.CreateIfAbsent(target, (stage, _) =>
        {
            working = stage;
            throw new IOException();
        }, ct);

        // Assert
        await failed.ShouldThrow<IOException>();
        var stage = working.ShouldNotBeNull();
        Directory.CreateDirectory(stage);
        var witness = Path.Join(stage, "previous");
        await File.WriteAllTextAsync(witness, "retained", ct);
        var lease = Directory.GetFiles(_directory.Path).ShouldHaveSingleItem();
        var marker = await File.ReadAllTextAsync(lease, ct);
        Func<Task> retry = async () => await FileTree.CreateIfAbsent(target, (_, _) => Task.CompletedTask, ct);
        await File.WriteAllTextAsync(lease, "unrelated", ct);
        await retry.ShouldThrow<IOException>();
        await File.WriteAllTextAsync(lease, new string('x', marker.Length), ct);
        await retry.ShouldThrow<IOException>();
        var kept = await File.ReadAllTextAsync(witness, ct);
        kept.ShouldBe("retained");
        await File.WriteAllTextAsync(lease, marker, ct);
        await retry();
        Directory.Exists(target).ShouldBeTrue();
        Directory.Exists(stage).ShouldBeFalse();
    }

    [Fact]
    public async Task A_foreign_file_in_the_generation_slot_blocks_cleanup_and_publication()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var target = Path.Join(_directory.Path, "product");
        string? pending = null;

        // Act
        Func<Task> fail = async () => await FileTree.CreateIfAbsent(target, async (stage, token) =>
        {
            pending = stage;
            Directory.Delete(stage);
            await File.WriteAllTextAsync(stage, "operator", token);
        }, ct);

        // Assert
        await fail.ShouldThrow<IOException>();
        var occupied = pending.ShouldNotBeNull();
        Func<Task> retry = async () => await FileTree.CreateIfAbsent(target, (_, _) => Task.CompletedTask, ct);
        await retry.ShouldThrow<IOException>();
        var kept = await File.ReadAllTextAsync(occupied, ct);
        kept.ShouldBe("operator");
        Directory.Exists(target).ShouldBeFalse();
        File.Delete(occupied);
        await retry();
        Directory.Exists(target).ShouldBeTrue();
    }

    [Fact]
    public async Task A_missing_completed_tree_fails_without_exposing_a_destination()
    {
        // Arrange
        var target = Path.Join(_directory.Path, "product");

        // Act
        Func<Task> fail = async () => await FileTree.CreateIfAbsent(target, (stage, _) =>
        {
            Directory.Delete(stage);
            return Task.CompletedTask;
        }, TestContext.Current.CancellationToken);

        // Assert
        await fail.ShouldThrow<IOException>();
        Directory.Exists(target).ShouldBeFalse();
    }

    [Fact]
    public async Task Invalid_destinations_and_precancelled_requests_leave_the_parent_empty()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var target = Path.Join(_directory.Path, "out");
        var root = Path.GetPathRoot(target).ShouldNotBeNull();
        Func<Task> empty = async () => await FileTree.CreateIfAbsent(string.Empty, (_, _) => throw new InvalidOperationException(), ct);
        Func<Task> filesystemRoot = async () => await FileTree.CreateIfAbsent(root, (_, _) => throw new InvalidOperationException(), ct);
        Func<Task> missingCallback = async () => await FileTree.CreateIfAbsent(target, null!, ct);
        Func<Task> precancelled = async () => await FileTree.CreateIfAbsent(target, (_, _) => throw new InvalidOperationException(), new CancellationToken(canceled: true));

        // Act, Assert
        await empty.ShouldThrow<ArgumentException>();
        await filesystemRoot.ShouldThrow<ArgumentException>();
        await missingCallback.ShouldThrow<ArgumentNullException>();
        await precancelled.ShouldThrow<OperationCanceledException>();
        Directory.GetFileSystemEntries(_directory.Path).ShouldBeEmpty();
    }

    [Fact]
    public async Task Existing_file_and_dangling_link_block_publication_before_staging()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var target = Path.Join(_directory.Path, "artifact");
        await File.WriteAllTextAsync(target, "operator", ct);

        // Act
        var occupied = await FileTree.CreateIfAbsent(target, (_, _) => throw new InvalidOperationException(), ct);

        // Assert
        occupied.ShouldBeFalse();
        var original = await File.ReadAllTextAsync(target, ct);
        original.ShouldBe("operator");
        File.Delete(target);
        if (!OperatingSystem.IsWindows())
        {
            File.CreateSymbolicLink(target, "missing");
            var dangling = await FileTree.CreateIfAbsent(target, (_, _) => throw new InvalidOperationException(), ct);
            dangling.ShouldBeFalse();
            new FileInfo(target).LinkTarget.ShouldBe("missing");
        }
    }

    [Fact]
    public void Competing_marker_reservations_retain_the_identity_committed_by_the_first_writer()
    {
        // Arrange
        var path = Path.Join(_directory.Path, "reservation");
        DirectoryPublicationLease.ReserveMarker(path, "first-");

        // Act
        var first = File.ReadAllText(path);

        // Assert
        first.ShouldStartWith("first-", StringComparison.Ordinal);

        DirectoryPublicationLease.ReserveMarker(path, "second-");
        File.ReadAllText(path).ShouldBe(first);
    }

    [Fact]
    public async Task A_directory_in_the_lease_slot_preserves_its_contents_and_blocks_publication()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var target = Path.Join(_directory.Path, "artifact");
        await FileTree.CreateIfAbsent(target, (_, _) => Task.CompletedTask, ct);
        Directory.Delete(target);
        var lease = Directory.GetFiles(_directory.Path).ShouldHaveSingleItem();
        File.Delete(lease);
        Directory.CreateDirectory(lease);
        var evidence = Path.Join(lease, "existing");
        await File.WriteAllTextAsync(evidence, "operator", ct);

        // Act
        Func<Task> publish = async () => await FileTree.CreateIfAbsent(target, (_, _) => throw new InvalidOperationException(), ct);

        // Assert
        await publish.ShouldThrow<IOException>();
        var retained = await File.ReadAllTextAsync(evidence, ct);
        retained.ShouldBe("operator");
        Directory.Exists(target).ShouldBeFalse();
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task Invalid_lease_modes_links_and_tokens_preserve_the_operator_entry()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var target = Path.Join(_directory.Path, "artifact");
        Func<Task> publish = async () => await FileTree.CreateIfAbsent(target, (_, _) => Task.CompletedTask, ct);
        await publish();
        Directory.Delete(target);
        var lease = Directory.GetFiles(_directory.Path).ShouldHaveSingleItem();
        var marker = await File.ReadAllTextAsync(lease, ct);
        var mode = File.GetUnixFileMode(lease);

        // Act
        File.SetUnixFileMode(lease, mode | UnixFileMode.GroupRead);

        // Assert
        await publish.ShouldThrow<IOException>();
        File.SetUnixFileMode(lease, mode);
        await File.WriteAllTextAsync(lease, marker[..^1] + "z", ct);
        await publish.ShouldThrow<IOException>();
        File.Delete(lease);
        var unowned = Path.Join(_directory.Path, "outside");
        await File.WriteAllTextAsync(unowned, marker, ct);
        File.CreateSymbolicLink(lease, unowned);
        await publish.ShouldThrow<IOException>();
        var preserved = await File.ReadAllTextAsync(unowned, ct);
        preserved.ShouldBe(marker);
        File.Delete(unowned);
        await publish.ShouldThrow<IOException>();
        new FileInfo(lease).LinkTarget.ShouldBe(unowned);
        Directory.Exists(target).ShouldBeFalse();
    }

    [Fact]
    public void Exclusive_move_reports_an_absent_destination_parent_and_preserves_a_directory_link()
    {
        // Arrange
        var tree = Path.Join(_directory.Path, "complete");
        Directory.CreateDirectory(tree);

        // Act
        Action move = () => ExclusiveDirectoryMove.TryMove(tree, Path.Join(_directory.Path, "absent", "target"));

        // Assert
        move.ShouldThrow<IOException>().InnerException.ShouldBeOfType<System.ComponentModel.Win32Exception>();
        Directory.Exists(tree).ShouldBeTrue();
        if (!OperatingSystem.IsWindows())
        {
            var link = Path.Join(_directory.Path, "alias");
            Directory.CreateSymbolicLink(link, tree);
            Action moveLink = () => ExclusiveDirectoryMove.TryMove(link, Path.Join(_directory.Path, "target"));
            moveLink.ShouldThrow<IOException>();
            new DirectoryInfo(link).LinkTarget.ShouldBe(tree);
        }
    }
}
