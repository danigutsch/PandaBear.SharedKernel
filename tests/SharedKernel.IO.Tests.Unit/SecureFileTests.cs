namespace SharedKernel.IO.Tests.Unit;

/// <summary>Tests that secure file writes are owner-only, atomic, and cancelable.</summary>
public sealed class SecureFileTests : IDisposable
{
    private const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private readonly TemporaryDirectory temporaryDirectory = new();

    private string DirectoryPath => temporaryDirectory.Path;

    /// <inheritdoc />
    public void Dispose() => temporaryDirectory.Dispose();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WriteAllBytes_publishes_the_original_bytes_with_private_permissions(bool overwrite)
    {
        // Arrange
        var path = Path.Combine(DirectoryPath, "data.bin");
        byte[] bytes = [0, 0xFF, 0x80, 13, 10];
        if (overwrite)
        {
            File.WriteAllText(path, "previous");
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(path, OwnerOnly | UnixFileMode.GroupRead);
            }
        }

        // Act
        SecureFile.WriteAllBytes(path, bytes, overwrite, TestContext.Current.CancellationToken);

        // Assert
        File.ReadAllBytes(path).ShouldBe(bytes);
        if (!OperatingSystem.IsWindows())
        {
            File.GetUnixFileMode(path).ShouldBe(OwnerOnly);
        }

        Directory.GetFileSystemEntries(DirectoryPath).ShouldBe([path]);
    }

    [Fact]
    public void The_stream_of_an_owner_only_file_keeps_no_copy_of_the_content_in_a_buffer()
    {
        // Act
        var options = SecureFile.OwnerOnlyOptions();

        // Assert
        options.BufferSize.ShouldBe(0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Post_publication_cleanup_retries_the_temporary_name_and_preserves_the_published_bytes(bool persistentFailure)
    {
        // Arrange
        var temporary = Path.Combine(DirectoryPath, ".data.tmp");
        var destination = Path.Combine(DirectoryPath, "data.bin");
        byte[] bytes = [0, 0xFF, 13, 10];
        File.WriteAllBytes(temporary, bytes);
        File.CreateHardLink(destination, temporary);
        Exception firstFailure = persistentFailure ? new IOException("Busy") : new UnauthorizedAccessException("Access denied");
        int attempts = 0;

        // Act
        var error = Record.Exception(() => SecureFile.DeletePublishedTemporary(temporary, destination, path =>
        {
            path.ShouldBe(temporary);
            if (++attempts == 1)
            {
                throw firstFailure;
            }

            if (persistentFailure)
            {
                throw new UnauthorizedAccessException("Access denied");
            }

            File.Delete(path);
        }));

        // Assert
        attempts.ShouldBe(2);
        File.ReadAllBytes(destination).ShouldBe(bytes);
        if (persistentFailure)
        {
            var failure = error.ShouldBeOfType<IOException>();
            failure.InnerException.ShouldBeSameAs(firstFailure);
            failure.Message.ShouldContain($"'{destination}' was published", StringComparison.Ordinal);
            failure.Message.ShouldContain($"'{temporary}' could not be deleted", StringComparison.Ordinal);
            File.ReadAllBytes(temporary).ShouldBe(bytes);
        }
        else
        {
            error.ShouldBeNull();
            Directory.GetFileSystemEntries(DirectoryPath).ShouldBe([destination]);
        }
    }

    [Fact]
    public async Task Concurrent_private_writes_publish_exactly_one_payload()
    {
        // Arrange
        var path = Path.Combine(DirectoryPath, "data.bin");
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var ct = TestContext.Current.CancellationToken;
        var writers = Enumerable.Range(1, 8).Select(async value =>
        {
            await start.Task.WaitAsync(ct);
            var error = Record.Exception(() => SecureFile.WriteAllBytes(path, [(byte)value], overwrite: false, ct));
            return (Value: value, Error: error);
        }).ToArray();

        // Act
        start.SetResult();
        var outcomes = await Task.WhenAll(writers);

        // Assert
        outcomes.Where(outcome => outcome.Error != null).ShouldAllSatisfy(outcome => outcome.Error.ShouldBeOfType<IOException>());
        var winner = outcomes.Where(outcome => outcome.Error == null).ShouldHaveSingleItem();
        var result = await File.ReadAllBytesAsync(path, ct);
        result.ShouldBe([(byte)winner.Value]);
        Directory.GetFileSystemEntries(DirectoryPath).ShouldBe([path]);
    }

    [Fact]
    public void WriteAllBytes_preserves_the_existing_file_on_refusal_or_cancellation()
    {
        // Arrange
        var path = Path.Combine(DirectoryPath, "data.bin");
        byte[] previous = [0, 0xFF];
        File.WriteAllBytes(path, previous);
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();

        // Act
        var refuse = () => SecureFile.WriteAllBytes(path, [1], overwrite: false, TestContext.Current.CancellationToken);
        var cancel = () => SecureFile.WriteAllBytes(path, [2], overwrite: true, canceled.Token);

        // Assert
        refuse.ShouldThrow<IOException>();
        cancel.ShouldThrow<OperationCanceledException>();
        File.ReadAllBytes(path).ShouldBe(previous);
        Directory.GetFileSystemEntries(DirectoryPath).ShouldBe([path]);
    }

    [Fact]
    public void TryCreate_publishes_the_bytes_privately_and_leaves_no_temporary_file()
    {
        // Arrange
        var path = Path.Combine(DirectoryPath, "data.bin");
        byte[] bytes = [0, 0xFF, 10];

        // Act
        var created = SecureFile.TryCreate(path, bytes, TestContext.Current.CancellationToken);

        // Assert
        created.ShouldBeTrue();
        File.ReadAllBytes(path).ShouldBe(bytes);
        Directory.GetFileSystemEntries(DirectoryPath).ShouldBe([path]);
        if (!OperatingSystem.IsWindows())
        {
            File.GetUnixFileMode(path).ShouldBe(OwnerOnly);
        }
    }

    [Fact]
    public void TryCreate_reports_and_keeps_an_existing_file()
    {
        // Arrange
        var path = Path.Combine(DirectoryPath, "data.bin");
        File.WriteAllText(path, "previous");

        // Act
        var created = SecureFile.TryCreate(path, [1], TestContext.Current.CancellationToken);

        // Assert
        created.ShouldBeFalse();
        File.ReadAllText(path).ShouldBe("previous");
        Directory.GetFileSystemEntries(DirectoryPath).ShouldBe([path]);
    }

    [UnixFact]
    public void TryCreate_reports_a_dangling_link_and_a_directory_and_follows_neither()
    {
        // Arrange
        var link = Path.Combine(DirectoryPath, "link");
        var directory = Path.Combine(DirectoryPath, "directory");
        File.CreateSymbolicLink(link, Path.Combine(DirectoryPath, "target"));
        Directory.CreateDirectory(directory);

        // Act
        var throughLink = SecureFile.TryCreate(link, [1], TestContext.Current.CancellationToken);
        var overDirectory = SecureFile.TryCreate(directory, [1], TestContext.Current.CancellationToken);

        // Assert
        throughLink.ShouldBeFalse();
        overDirectory.ShouldBeFalse();
        Directory.GetFileSystemEntries(DirectoryPath).ShouldBeEquivalentTo([link, directory]);
        Directory.GetFileSystemEntries(directory).ShouldBeEmpty();
    }

    [Fact]
    public void TryCreate_throws_for_a_failure_other_than_an_existing_entry()
    {
        // Arrange
        var path = Path.Combine(DirectoryPath, "absent", "data.bin");

        // Act
        Action create = () => SecureFile.TryCreate(path, [1], TestContext.Current.CancellationToken);

        // Assert
        create.ShouldThrow<DirectoryNotFoundException>();
    }

    [Fact]
    public void WriteAllText_creates_file_readable_only_by_owner()
    {
        // Arrange
        var path = Path.Combine(DirectoryPath, "out.json");

        // Act
        SecureFile.WriteAllText(path, "content", overwrite: false);

        // Assert
        File.ReadAllText(path).ShouldBe("content");
        if (!OperatingSystem.IsWindows())
        {
            File.GetUnixFileMode(path).ShouldBe(OwnerOnly);
        }
    }

    [Fact]
    public void WriteAllText_refuses_to_replace_existing_file_without_overwrite()
    {
        // Arrange
        var path = Path.Combine(DirectoryPath, "out.json");
        File.WriteAllText(path, "existing");
        var action = () => SecureFile.WriteAllText(path, "new", overwrite: false);

        // Act
        action.ShouldThrow<IOException>();

        // Assert
        File.ReadAllText(path).ShouldBe("existing");
    }

    [Fact]
    public void WriteAllText_overwrite_replaces_content_and_narrows_permissions()
    {
        // Arrange
        var path = Path.Combine(DirectoryPath, "out.json");
        File.WriteAllText(path, "existing");
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, OwnerOnly | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
        }

        // Act
        SecureFile.WriteAllText(path, "new", overwrite: true);

        // Assert
        File.ReadAllText(path).ShouldBe("new");
        if (!OperatingSystem.IsWindows())
        {
            File.GetUnixFileMode(path).ShouldBe(OwnerOnly);
        }
    }

    [Fact]
    public void WriteAllText_leaves_no_temporary_files()
    {
        // Arrange
        var path = Path.Combine(DirectoryPath, "out.json");

        // Act
        SecureFile.WriteAllText(path, "content", overwrite: false);

        // Assert
        Directory.GetFiles(DirectoryPath).ShouldBe([path]);
    }

    [Fact]
    public void WriteAllText_with_a_token_canceled_before_the_move_leaves_neither_a_temporary_file_nor_the_file()
    {
        // Arrange
        var path = Path.Combine(DirectoryPath, "out.json");
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var action = () => SecureFile.WriteAllText(path, "content".AsSpan(), overwrite: false, cancellation.Token);

        // Act
        action.ShouldThrow<OperationCanceledException>();

        // Assert
        Directory.GetFileSystemEntries(DirectoryPath).ShouldBeEmpty();
    }

    [Fact]
    public void WriteAllText_with_a_canceled_token_stops_before_it_creates_the_temporary_file()
    {
        // Arrange
        // WHY: creating the temporary file in a missing directory would fail, so only a write that stops first reports the
        // cancellation.
        var path = Path.Combine(DirectoryPath, "missing", "out.json");
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var action = () => SecureFile.WriteAllText(path, "content".AsSpan(), overwrite: false, cancellation.Token);

        // Act
        action.ShouldThrow<OperationCanceledException>();

        // Assert
        Directory.GetFileSystemEntries(DirectoryPath).ShouldBeEmpty();
    }

    [Fact]
    public void WriteAllText_with_a_token_canceled_before_the_move_keeps_the_file_it_would_replace()
    {
        // Arrange
        var path = Path.Combine(DirectoryPath, "out.json");
        File.WriteAllText(path, "existing");
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        var action = () => SecureFile.WriteAllText(path, "new".AsSpan(), overwrite: true, cancellation.Token);

        // Act
        action.ShouldThrow<OperationCanceledException>();

        // Assert
        File.ReadAllText(path).ShouldBe("existing");
        Directory.GetFileSystemEntries(DirectoryPath).ShouldBe([path]);
    }

    [Fact]
    public void WriteAllText_deletes_its_temporary_file_when_the_file_cannot_be_moved_into_place()
    {
        // Arrange
        var path = Directory.CreateDirectory(Path.Combine(DirectoryPath, "out.json")).FullName;
        var action = () => SecureFile.WriteAllText(path, "content", overwrite: true);

        // Act
        action.ShouldThrow<IOException>();

        // Assert
        Directory.GetFileSystemEntries(DirectoryPath).ShouldBe([path]);
        Directory.GetFileSystemEntries(path).ShouldBeEmpty();
    }

}
