using System.Runtime.Versioning;
using SharedKernel.Testing;

namespace SharedKernel.AI.Agents.Tests.Unit;

/// <summary>Checks the tools that change files.</summary>
public sealed class ChangingToolsTests
{
    [Fact]
    public async Task An_edit_replaces_text_that_occurs_once()
    {
        // Arrange
        using var files = new TestFiles().Add("a.cs", "one\ntwo\nthree\n");

        // Act
        var answer = await files.Call("edit_file", new() { ["path"] = "a.cs", ["oldText"] = "two\nthree", ["newText"] = "2\n3" });

        // Assert
        answer.ShouldBe("Changed 'a.cs' at line 2.");
        files.Text("a.cs").ShouldBe("one\n2\n3\n");
    }

    [Theory]
    [InlineData("four", "x", "The text does not occur in 'a.cs'. Read the file again: it must match exactly, with every space.")]
    [InlineData("o", "x", "The text occurs 2 times in 'a.cs'. Add the lines around it, so that it occurs once.")]
    [InlineData("", "x", "The old text is empty. Use write_file to create a file.")]
    [InlineData("one", "one", "The new text is the same as the old text.")]
    public async Task An_edit_that_is_not_clear_changes_nothing(string oldText, string newText, string expected)
    {
        // Arrange
        using var files = new TestFiles().Add("a.cs", "one\ntwo\n");

        // Act
        var refusal = await files.Refusal("edit_file", new() { ["path"] = "a.cs", ["oldText"] = oldText, ["newText"] = newText });

        // Assert
        refusal.ShouldBe(expected);
        files.Text("a.cs").ShouldBe("one\ntwo\n");
    }

    [Fact]
    public async Task Overlapping_text_counts_as_several_places()
    {
        // Arrange
        using var files = new TestFiles().Add("a.cs", "aaa");

        // Act
        var refusal = await files.Refusal("edit_file", new() { ["path"] = "a.cs", ["oldText"] = "aa", ["newText"] = "b" });

        // Assert
        refusal.ShouldStartWith("The text occurs 2 times", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_edit_keeps_the_line_ends_and_the_byte_order_mark()
    {
        // Arrange
        using var files = new TestFiles();
        await File.WriteAllBytesAsync(files.At("a.cs"), [0xEF, 0xBB, 0xBF, .. "one\r\ntwo\r\n"u8], TestContext.Current.CancellationToken);

        // Act
        await files.Call("edit_file", new() { ["path"] = "a.cs", ["oldText"] = "one\ntwo", ["newText"] = "1\n2\n3" });

        // Assert
        var bytes = await File.ReadAllBytesAsync(files.At("a.cs"), TestContext.Current.CancellationToken);
        bytes.ShouldBe([0xEF, 0xBB, 0xBF, .. "1\r\n2\r\n3\r\n"u8]);
    }

    [Fact]
    public async Task A_file_is_written_with_the_directories_above_it()
    {
        // Arrange
        using var files = new TestFiles().Add("old.txt", "old");

        // Act
        var created = await files.Call("write_file", new() { ["path"] = "src/new/a.cs", ["text"] = "text\n" });
        var replaced = await files.Call("write_file", new() { ["path"] = "old.txt", ["text"] = "new" });

        // Assert
        created.ShouldBe("Created 'src/new/a.cs'.");
        replaced.ShouldBe("Replaced 'old.txt'.");
        var bytes = await File.ReadAllBytesAsync(files.At("src/new/a.cs"), TestContext.Current.CancellationToken);
        bytes.ShouldBe([.. "text\n"u8]);
        files.Text("old.txt").ShouldBe("new");
    }

    [Fact]
    public async Task A_path_below_a_file_is_explained()
    {
        // Arrange
        using var files = new TestFiles().Add("a", "");

        // Act
        var refusal = await files.Refusal("write_file", new() { ["path"] = "a/b.cs", ["text"] = "" });

        // Assert
        refusal.ShouldBe("'a/b.cs' cannot be written.");
    }

    [Fact]
    public async Task A_file_that_is_too_large_is_not_written()
    {
        // Arrange
        using var files = new TestFiles();

        // Act
        var refusal = await files.Refusal("write_file", new() { ["path"] = "a.txt", ["text"] = new string('x', (1024 * 1024) + 1) });

        // Assert
        refusal.ShouldBe("The text is larger than 1 MiB.");
        File.Exists(files.At("a.txt")).ShouldBeFalse();
    }

    [Fact]
    public async Task A_file_can_be_deleted_but_a_directory_cannot()
    {
        // Arrange
        using var files = new TestFiles().Add("src/a.cs", "");

        // Act
        var refusal = await files.Refusal("delete_file", new() { ["path"] = "src" });
        var missing = await files.Refusal("delete_file", new() { ["path"] = "b.cs" });
        var answer = await files.Call("delete_file", new() { ["path"] = "src/a.cs" });

        // Assert
        refusal.ShouldBe("'src' is not a file.");
        missing.ShouldBe("'b.cs' does not exist.");
        answer.ShouldBe("Deleted 'src/a.cs'.");
        File.Exists(files.At("src/a.cs")).ShouldBeFalse();
    }

    [Fact]
    public async Task Files_that_must_not_change_are_refused_by_every_tool()
    {
        // Arrange
        using var files = new TestFiles().Add("src/a.cs", "one").Add("tests/a.cs", "one");
        files.Workspace = new AgentWorkspace(files.Root) { CanChange = static path => path.StartsWith("tests/", StringComparison.Ordinal) };

        // Act
        string[] refusals =
        [
            await files.Refusal("edit_file", new() { ["path"] = "src/a.cs", ["oldText"] = "one", ["newText"] = "two" }),
            await files.Refusal("write_file", new() { ["path"] = "/workspace/src/a.cs", ["text"] = "two" }),
            await files.Refusal("delete_file", new() { ["path"] = "./src/a.cs" }),
        ];
        await files.Call("edit_file", new() { ["path"] = "tests/a.cs", ["oldText"] = "one", ["newText"] = "two" });

        // Assert
        refusals.ShouldAllSatisfy(static refusal => refusal.ShouldBe("'src/a.cs' must not change in this step."));
        files.Text("src/a.cs").ShouldBe("one");
        files.Text("tests/a.cs").ShouldBe("two");
    }

    [Fact(SkipType = typeof(PlatformProbes), SkipUnless = nameof(PlatformProbes.IsLinux), Skip = PlatformProbes.NotLinuxReason)]
    [UnsupportedOSPlatform("windows")]
    public async Task A_changed_script_stays_executable()
    {
        // Arrange
        using var files = new TestFiles().Add("a.sh", "one");
        const UnixFileMode Mode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
        File.SetUnixFileMode(files.At("a.sh"), Mode);

        // Act
        await files.Call("edit_file", new() { ["path"] = "a.sh", ["oldText"] = "one", ["newText"] = "two" });

        // Assert
        File.GetUnixFileMode(files.At("a.sh")).ShouldBe(Mode);
    }

    [Theory]
    [InlineData("one\r\ntwo\r\n", "one\r\ntwo", "1\r\n2", "1\r\n2\r\n")]
    [InlineData("one\r\ntwo\nthree\n", "two\nthree", "2\n3", "one\r\n2\n3\n")]
    [InlineData("one\ntwo\n", "one\ntwo", "1\n2", "1\n2\n")]
    [InlineData("abc", "b", "1\n2", "a1\n2c")]
    public async Task An_edit_adds_no_other_line_ends(string text, string oldText, string newText, string expected)
    {
        // Arrange
        using var files = new TestFiles().Add("a.txt", text);

        // Act
        await files.Call("edit_file", new() { ["path"] = "a.txt", ["oldText"] = oldText, ["newText"] = newText });

        // Assert
        files.Text("a.txt").ShouldBe(expected);
    }
}
