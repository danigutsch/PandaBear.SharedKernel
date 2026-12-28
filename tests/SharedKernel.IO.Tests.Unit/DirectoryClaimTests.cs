namespace SharedKernel.IO.Tests.Unit;

/// <summary>Verifies that one owner at a time holds a directory.</summary>
public sealed class DirectoryClaimTests : IDisposable
{
    private readonly TemporaryDirectory directory = new();

    /// <inheritdoc />
    public void Dispose() => directory.Dispose();

    [Fact]
    public void A_claim_names_its_directory_and_keeps_an_empty_marker_file_in_it()
    {
        // Act
        using var claim = DirectoryClaim.Acquire(directory.Path);

        // Assert
        claim.DirectoryPath.ShouldBe(directory.Path);
        var marker = Path.Join(directory.Path, DirectoryClaim.MarkerName);
        marker.ShouldExistAsFile();
        new FileInfo(marker).Length.ShouldBe(0);
    }

    [Fact]
    public void A_second_claim_in_the_same_process_fails_and_names_the_directory()
    {
        // Arrange
        using var first = DirectoryClaim.Acquire(directory.Path);
        Action second = () => DirectoryClaim.Acquire(directory.Path).Dispose();

        // Act
        var exception = second.ShouldThrow<IOException>();

        // Assert
        exception.Message.ShouldContain(directory.Path, StringComparison.Ordinal);
        exception.InnerException.ShouldNotBeNull();
    }

    [Fact]
    public void The_directory_is_free_again_after_dispose_and_the_marker_file_stays()
    {
        // Arrange
        var first = DirectoryClaim.Acquire(directory.Path);
        first.Dispose();
        first.Dispose();

        // Act
        using var second = DirectoryClaim.Acquire(directory.Path);

        // Assert
        Path.Join(directory.Path, DirectoryClaim.MarkerName).ShouldExistAsFile();
    }

    [Fact]
    public void A_marker_file_that_an_earlier_owner_left_does_not_block_a_claim()
    {
        // Arrange
        var marker = Path.Join(directory.Path, DirectoryClaim.MarkerName);
        File.WriteAllText(marker, "left behind");

        // Act
        using var claim = DirectoryClaim.Acquire(directory.Path);

        // Assert
        claim.DirectoryPath.ShouldBe(directory.Path);
    }

    [Fact]
    public void A_missing_directory_is_reported_and_not_created()
    {
        // Arrange
        var missing = Path.Join(directory.Path, "missing");
        Action acquire = () => DirectoryClaim.Acquire(missing).Dispose();

        // Act
        var exception = acquire.ShouldThrow<DirectoryNotFoundException>();

        // Assert
        exception.Message.ShouldContain(missing, StringComparison.Ordinal);
        missing.ShouldNotExistAsDirectory();
    }

    [Fact]
    public void A_relative_path_is_claimed_by_its_full_path()
    {
        // Arrange
        var relative = Path.GetRelativePath(Environment.CurrentDirectory, directory.Path);

        // Act
        using var claim = DirectoryClaim.Acquire(relative);

        // Assert
        claim.DirectoryPath.ShouldBe(directory.Path);
    }

    [Fact]
    public void A_file_system_that_lets_the_marker_file_be_opened_twice_is_refused_and_the_directory_stays_free()
    {
        // Arrange
        var other = Path.Join(directory.Path, "other");
        Action acquire = () => DirectoryClaim.Acquire(directory.Path, _ => new FileStream(other, FileMode.Create)).Dispose();

        // Act
        var exception = acquire.ShouldThrow<IOException>();
        using var claim = DirectoryClaim.Acquire(directory.Path);

        // Assert
        exception.Message.ShouldContain(directory.Path, StringComparison.Ordinal);
        claim.DirectoryPath.ShouldBe(directory.Path);
    }

    [Fact(SkipType = typeof(LockHolder), SkipUnless = nameof(LockHolder.IsAvailable), Skip = "The shell or flock is not available.")]
    public async Task Another_process_that_holds_the_marker_file_blocks_a_claim_until_it_ends_even_when_it_is_killed()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        using var holder = await LockHolder.Start(Path.Join(directory.Path, DirectoryClaim.MarkerName), ct);
        Action acquire = () => DirectoryClaim.Acquire(directory.Path).Dispose();

        // Act
        var exception = acquire.ShouldThrow<IOException>();
        await holder.Kill(ct);
        using var claim = DirectoryClaim.Acquire(directory.Path);

        // Assert
        exception.Message.ShouldContain(directory.Path, StringComparison.Ordinal);
        claim.DirectoryPath.ShouldBe(directory.Path);
    }
}
