using System.Runtime.Versioning;
using SharedKernel.IO;
using static SharedKernel.Workstation.Tests.Unit.StuckScenario;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests where private temporary files can be, and that they are removed.</summary>
[Trait(TestTraitNames.CapabilityName, "GitHome")]
[UnsupportedOSPlatform("windows")]
public sealed class ScratchDirectoryTests
{
    [UnixTheory]
    [InlineData("700")]
    [InlineData("755")]
    [InlineData("1777")]
    public async Task A_parent_that_others_cannot_change_is_used(string mode)
    {
        // Arrange
        using HomeScenario home = new();
        File.SetUnixFileMode(home.Home, Mode(mode));

        // Act
        var status = await new ScratchDirectory(home.Home).Use(static async path =>
        {
            await File.WriteAllTextAsync(Path.Join(path, "file"), "text", TestContext.Current.CancellationToken);
            return UnixFileStatus.ReadPath(path);
        });

        // Assert
        status.Type.ShouldBe(UnixFileType.Directory);
        status.Mode.ShouldBe(HomeFileModes.OwnerOnlyDirectory);
        Directory.GetFileSystemEntries(home.Home).ShouldBeEmpty();
    }

    [UnixTheory]
    [InlineData("777")]
    [InlineData("757")]
    [InlineData("707")]
    [InlineData("702")]
    public async Task A_parent_that_others_can_change_is_refused(string mode)
    {
        // Arrange
        using HomeScenario home = new();
        File.SetUnixFileMode(home.Home, Mode(mode));
        Func<Task> use = async () => await new ScratchDirectory(home.Home).Use(static async path => await Task.FromResult(path));

        // Act
        var exception = await use.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldStartWith($"{home.Home} cannot hold private files.", StringComparison.Ordinal);
        Directory.GetFileSystemEntries(home.Home).ShouldBeEmpty();
    }

    [UnixTheory]
    [InlineData("link")]
    [InlineData("file")]
    [InlineData("missing")]
    public async Task A_parent_that_is_no_directory_itself_is_refused(string kind)
    {
        // Arrange
        using HomeScenario home = new();
        Directory.CreateDirectory(home.PathOf("real"));
        File.CreateSymbolicLink(home.PathOf("link"), home.PathOf("real"));
        home.WithInstalled("file", string.Empty);
        Func<Task> use = async () => await new ScratchDirectory(home.PathOf(kind)).Use(static async path => await Task.FromResult(path));

        // Act, Assert
        var exception = await use.ShouldThrow<InvalidOperationException>();
        exception.Message.ShouldStartWith($"{home.PathOf(kind)} cannot hold private files.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("1777", 0, true)]
    [InlineData("755", 0, false)]
    [InlineData("1777", 1000, false)]
    [InlineData("700", 1000, false)]
    public void A_parent_of_another_account_must_be_that_of_root_with_a_sticky_bit(string mode, uint owner, bool expected)
    {
        // Act
        var isSafe = ScratchDirectory.IsSafeParent(UnixFileType.Directory, Mode(mode), owner, isOwn: false);

        // Assert
        isSafe.ShouldBe(expected);
    }

    [Theory]
    [InlineData(UnixFileType.Directory, "700", true, true)]
    [InlineData(UnixFileType.Directory, "2700", true, true)]
    [InlineData(UnixFileType.Directory, "755", true, false)]
    [InlineData(UnixFileType.Directory, "700", false, false)]
    [InlineData(UnixFileType.SymbolicLink, "700", true, false)]
    public void A_directory_that_is_not_private_after_its_creation_is_refused(UnixFileType type, string mode, bool isOwn, bool expected)
    {
        // Act
        var isPrivate = ScratchDirectory.IsPrivate(type, Mode(mode), isOwn);

        // Assert
        isPrivate.ShouldBe(expected);
    }

    [UnixTheory]
    [InlineData("runtime", "runtime", "XDG_RUNTIME_DIR")]
    [InlineData("link", "link", "XDG_RUNTIME_DIR")]
    [InlineData("missing", "temporary", "TMPDIR")]
    [InlineData("", "temporary", "TMPDIR")]
    [InlineData(null, "temporary", "TMPDIR")]
    public void The_runtime_directory_comes_before_the_temporary_one(string? runtime, string expected, string variable)
    {
        // Arrange
        using HomeScenario home = new();
        Directory.CreateDirectory(home.PathOf("runtime"));
        File.CreateSymbolicLink(home.PathOf("link"), home.PathOf("runtime"));

        // Act
        var scratch = ScratchDirectory.Of(string.IsNullOrEmpty(runtime) ? runtime : home.PathOf(runtime), home.PathOf("temporary") + "/");

        // Assert
        scratch.Parent.ShouldBe(home.PathOf(expected));
        scratch.Variable.ShouldBe(variable);
    }

    [UnixTheory]
    [InlineData("TMPDIR")]
    [InlineData("XDG_RUNTIME_DIR")]
    public async Task A_refused_parent_names_the_variable_that_chooses_it(string variable)
    {
        // Arrange
        using HomeScenario home = new();
        Func<Task> use = async () => await new ScratchDirectory(home.PathOf("missing"), variable).Use(static async path => await Task.FromResult(path));

        // Act, Assert
        var exception = await use.ShouldThrow<InvalidOperationException>();
        exception.Message.ShouldEndWith($" Set {variable} to a directory of yours.", StringComparison.Ordinal);
    }

    [UnixTheory]
    [InlineData("directory")]
    [InlineData("link")]
    [InlineData("dangling")]
    public async Task An_entry_that_exists_already_is_refused_and_kept(string name)
    {
        // Arrange
        using HomeScenario home = new();
        home.WithInstalled("directory/file", "text");
        File.SetUnixFileMode(home.PathOf("directory"), HomeFileModes.OwnerOnlyDirectory);
        File.CreateSymbolicLink(home.PathOf("link"), home.PathOf("directory"));
        File.CreateSymbolicLink(home.PathOf("dangling"), home.PathOf("missing"));
        ScratchDirectory scratch = new(home.Home) { Name = () => name };
        Func<Task> use = async () => await scratch.Use(static async path => await Task.FromResult(path));

        // Act
        var exception = await use.ShouldThrow<IOException>();

        // Assert
        exception.Message.ShouldBe($"{home.PathOf(name)} exists already, so it is not used for private files. Run the command again.");
        Directory.GetFileSystemEntries(home.Home).Length.ShouldBe(3);
        home.Installed("directory/file").ShouldBe("text");
    }

    [UnprivilegedUnixFact]
    public async Task A_failure_is_not_hidden_by_a_directory_that_cannot_be_removed()
    {
        // Arrange
        using StuckScenario stuck = new();
        Func<Task> use = async () => await stuck.Use(static () => throw new TimeoutException("original"));

        // Act, Assert
        var exception = await use.ShouldThrow<TimeoutException>();
        exception.Message.ShouldBe("original");
    }

    [UnprivilegedUnixFact]
    public async Task A_directory_that_cannot_be_removed_is_reported()
    {
        // Arrange
        using StuckScenario stuck = new();
        Func<Task> use = async () => await stuck.Use(static () => 1);

        // Act, Assert
        var exception = await use.ShouldThrow<IOException>();
        exception.Message.ShouldBe($"The private directory {stuck.Path} cannot be removed. Remove it yourself.");
    }
}
