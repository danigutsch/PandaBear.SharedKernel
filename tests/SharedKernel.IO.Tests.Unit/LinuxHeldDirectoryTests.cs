using System.Runtime.Versioning;

namespace SharedKernel.IO.Tests.Unit;

/// <summary>Verifies that a held directory stays the same one whatever happens to its name.</summary>
[SupportedOSPlatform("linux")]
public sealed class LinuxHeldDirectoryTests : IDisposable
{
    private const UnixFileMode Private = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    private readonly TemporaryDirectory _directory = new();

    private string Home => Path.Join(_directory.Path, "home");

    /// <inheritdoc />
    public void Dispose() => _directory.Dispose();

    [LinuxFact]
    public void A_name_below_a_held_directory_reaches_it_after_the_directory_was_replaced()
    {
        // Arrange
        Directory.CreateDirectory(Home);
        using var held = LinuxHeldDirectory.Open(Home);
        Directory.Move(Home, Home + ".moved");
        Directory.CreateDirectory(Home);

        // Act
        File.WriteAllText(held.PathOf("file"), "content");

        // Assert
        Path.Join(Home, "file").ShouldNotExistAsFile();
        Path.Join(Home + ".moved", "file").ShouldExistAsFile();
        held.IsAt(Home).ShouldBeFalse();
        held.IsAt(Home + ".moved").ShouldBeTrue();
        held.IsAt(Home + ".missing").ShouldBeFalse();
    }

    [LinuxFact]
    public void A_symbolic_link_anywhere_on_the_path_is_refused()
    {
        // Arrange
        Directory.CreateDirectory(Path.Join(Home, "child"));
        Directory.CreateSymbolicLink(Path.Join(_directory.Path, "link"), Home);
        Directory.CreateSymbolicLink(Path.Join(Home, "inner"), Path.Join(Home, "child"));
        using var held = LinuxHeldDirectory.Open(Home);

        // Act
        Exception?[] refused =
        [
            Record.Exception(() => LinuxHeldDirectory.Open(Path.Join(_directory.Path, "link"))),
            Record.Exception(() => LinuxHeldDirectory.Open(Path.Join(_directory.Path, "link", "child"))),
            Record.Exception(() => held.OpenChild("inner")),
            Record.Exception(() => held.OpenOrCreateChild("inner", Private)),
        ];

        // Assert
        refused.ShouldAllSatisfy(static exception => exception.ShouldBeOfType<IOException>());
    }

    [LinuxFact]
    public void A_child_that_nothing_has_is_null_and_is_created_with_exactly_the_given_mode()
    {
        // Arrange
        Directory.CreateDirectory(Home);
        using var held = LinuxHeldDirectory.Open(Home);
        var missing = held.OpenChild("child");

        // Act
        using var created = held.OpenOrCreateChild("child", Private);

        // Assert
        missing.ShouldBeNull();
        created.ReadStatus().Mode.ShouldBe(Private);
        created.ReadStatus().IsOwnedByCurrentUser.ShouldBeTrue();
        created.IsAt(Path.Join(Home, "child")).ShouldBeTrue();
    }

    [LinuxFact]
    public void A_file_in_the_place_of_a_child_is_refused_and_kept()
    {
        // Arrange
        Directory.CreateDirectory(Home);
        File.WriteAllText(Path.Join(Home, "child"), "kept");
        using var held = LinuxHeldDirectory.Open(Home);

        // Act
        var error = Record.Exception(() => held.OpenOrCreateChild("child", Private));

        // Assert
        error.ShouldBeOfType<IOException>();
        File.ReadAllText(Path.Join(Home, "child")).ShouldBe("kept");
    }

    [LinuxFact]
    public void Only_one_holder_can_have_the_lock_until_it_is_disposed()
    {
        // Arrange
        Directory.CreateDirectory(Home);
        using var second = LinuxHeldDirectory.Open(Home);
        var first = LinuxHeldDirectory.Open(Home);

        // Act
        var isFirstLocked = first.TryLock();
        var isSecondLocked = second.TryLock();
        first.Dispose();
        first.Dispose();
        var isSecondLockedLater = second.TryLock();

        // Assert
        isFirstLocked.ShouldBeTrue();
        isSecondLocked.ShouldBeFalse();
        isSecondLockedLater.ShouldBeTrue();
    }

    [LinuxFact]
    public void Disposal_releases_the_lock_while_a_forked_child_still_has_the_directory_open()
    {
        // Arrange
        Directory.CreateDirectory(Home);
        using var second = LinuxHeldDirectory.Open(Home);
        var first = LinuxHeldDirectory.Open(Home);
        first.TryLock().ShouldBeTrue();

        // WHY: The retained handle keeps the open file description alive, as a forked child does until it executes its program.
        var isRetained = false;
        first.Handle.DangerousAddRef(ref isRetained);

        // Act
        first.Dispose();
        var isLocked = second.TryLock();
        first.Handle.DangerousRelease();

        // Assert
        isLocked.ShouldBeTrue();
    }

    [LinuxFact]
    public void A_flush_reaches_the_disk_without_an_error()
    {
        // Arrange
        Directory.CreateDirectory(Home);
        using var held = LinuxHeldDirectory.Open(Home);

        // Act
        var error = Record.Exception(held.Flush);

        // Assert
        error.ShouldBeNull();
    }

    [LinuxTheory]
    [InlineData("")]
    [InlineData(".")]
    [InlineData("..")]
    [InlineData("a/b")]
    [InlineData("a\0b")]
    public void A_child_must_be_one_name(string name)
    {
        // Arrange
        Directory.CreateDirectory(Home);
        using var held = LinuxHeldDirectory.Open(Home);

        // Act
        var error = Record.Exception(() => held.PathOf(name));

        // Assert
        error.ShouldBeOfType<ArgumentException>().ParamName.ShouldBe("name");
    }

    [LinuxTheory]
    [InlineData("relative")]
    [InlineData("/tmp/../etc")]
    [InlineData("/tmp//x")]
    [InlineData("/tmp/")]
    [InlineData("")]
    [InlineData("/a\0b")]
    public void A_path_that_is_not_absolute_and_normalized_is_refused(string path)
    {
        // Act
        var error = Record.Exception(() => LinuxHeldDirectory.Open(path));

        // Assert
        error.ShouldBeOfType<ArgumentException>().ParamName.ShouldBe("path");
    }

    [LinuxFact]
    public void The_root_directory_can_be_held()
    {
        // Act
        using var root = LinuxHeldDirectory.Open("/");

        // Assert
        root.IsAt("/").ShouldBeTrue();
    }
}
