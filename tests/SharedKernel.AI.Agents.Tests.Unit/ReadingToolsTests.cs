using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text.Json;
using SharedKernel.Testing;

namespace SharedKernel.AI.Agents.Tests.Unit;

/// <summary>Checks the tools that list, search and read files.</summary>
public sealed class ReadingToolsTests
{
    [Fact]
    public async Task Files_are_listed_in_order_without_the_hidden_directories()
    {
        // Arrange
        using var files = new TestFiles().Add("src/B.cs", "").Add("src/A.cs", "").Add("README.md", "").Add("C.cs", "")
            .Add("src/bin/Out.cs", "").Add("obj/Out.cs", "").Add("node_modules/a/index.js", "").Add(".git/config", "");

        // Act
        var all = await files.Call("list_files", []);
        var some = await files.Call("list_files", new() { ["path"] = "./src/", ["name"] = "A*" });
        var glob = await files.Call("list_files", new() { ["name"] = "**/*.cs" });
        var below = await files.Call("list_files", new() { ["name"] = "src/*.cs" });
        var none = await files.Call("list_files", new() { ["name"] = "*.CS" });

        // Assert
        all.ShouldBe("C.cs\nREADME.md\nsrc/A.cs\nsrc/B.cs");
        some.ShouldBe("src/A.cs");
        glob.ShouldBe("C.cs\nsrc/A.cs\nsrc/B.cs");
        below.ShouldBe("src/A.cs\nsrc/B.cs");
        none.ShouldBe("No files match.");
    }

    [Fact]
    public async Task A_long_list_says_how_much_is_missing()
    {
        // Arrange
        using var files = new TestFiles();
        foreach (var number in Enumerable.Range(1000, 305))
        {
            files.Add($"{number}.txt", "");
        }

        // Act
        var list = await files.Call("list_files", []);

        // Assert
        list.Split('\n').Length.ShouldBe(301);
        list.ShouldEndWith("\n(5 more files. Narrow the path or the name.)", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_search_returns_the_file_the_line_number_and_the_line()
    {
        // Arrange
        using var files = new TestFiles().Add("a.cs", "one\r\n  two 22\r\n").Add("b.md", "two 3\n").Add("c.bin", "two 4\0").Add("obj/d.cs", "two 5");

        // Act
        var all = await files.Call("search_files", new() { ["pattern"] = @"two \d+" });
        var some = await files.Call("search_files", new() { ["pattern"] = "two", ["name"] = "*.cs" });
        var none = await files.Call("search_files", new() { ["pattern"] = "three" });

        // Assert
        all.ShouldBe("a.cs:2:   two 22\nb.md:1: two 3\n(Not searched, because they are no text or too large: 1 file.)");
        some.ShouldBe("a.cs:2:   two 22");
        none.ShouldBe("No lines match.\n(Not searched, because they are no text or too large: 1 file.)");
    }

    [Fact]
    public async Task A_search_stops_at_100_lines_and_says_so()
    {
        // Arrange
        using var files = new TestFiles().Add("a.txt", string.Concat(Enumerable.Repeat("x\n", 150)));

        // Act
        var found = await files.Call("search_files", new() { ["pattern"] = "x" });

        // Assert
        found.Split('\n').Length.ShouldBe(101);
        found.ShouldEndWith("\n(There are more. Narrow the pattern, the path or the name.)", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("(")]
    [InlineData("(?=x)y")]
    public async Task A_search_explains_a_pattern_it_cannot_use(string pattern)
    {
        // Arrange
        using var files = new TestFiles();

        // Act
        var refusal = await files.Refusal("search_files", new() { ["pattern"] = pattern });

        // Assert
        refusal.ShouldStartWith("The pattern cannot be used:", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_file_is_read_in_parts_with_line_numbers()
    {
        // Arrange
        using var files = new TestFiles().Add("a.txt", "one\ntwo\nthree\nfour\n");

        // Act
        var all = await files.Call("read_file", new() { ["path"] = "a.txt" });
        var part = await files.Call("read_file", new() { ["path"] = "/workspace/a.txt", ["start"] = 2, ["count"] = 2 });
        var beyond = await files.Refusal("read_file", new() { ["path"] = "a.txt", ["start"] = 9 });

        // Assert
        all.ShouldBe("1\tone\n2\ttwo\n3\tthree\n4\tfour");
        part.ShouldBe("2\ttwo\n3\tthree\n(The file has 4 lines. Read on from line 4.)");
        beyond.ShouldBe("The file has only 4 lines.");
    }

    [Fact]
    public async Task Long_files_and_long_lines_are_shortened_visibly()
    {
        // Arrange
        using var files = new TestFiles().Add("a.txt", new string('x', 3000) + string.Concat(Enumerable.Repeat("\ny", 999)));

        // Act
        var text = await files.Call("read_file", new() { ["path"] = "a.txt", ["count"] = 5000 });

        // Assert
        var lines = text.Split('\n');
        lines.Length.ShouldBe(501);
        lines[0].ShouldBe("1\t" + new string('x', 1000) + " (2000 more characters)");
        lines[^1].ShouldBe("(The file has 1000 lines. Read on from line 501.)");
    }

    [Fact]
    public async Task An_empty_file_is_called_empty()
    {
        // Arrange
        using var files = new TestFiles().Add("a.txt", "");

        // Act
        var text = await files.Call("read_file", new() { ["path"] = "a.txt" });

        // Assert
        text.ShouldBe("The file is empty.");
    }

    [Fact]
    public async Task Files_that_are_no_text_or_too_large_are_refused()
    {
        // Arrange
        using var files = new TestFiles().Add("a.bin", "a\0b").Add("large.txt", new string('x', (1024 * 1024) + 1));
        await File.WriteAllBytesAsync(files.At("latin.txt"), [0x61, 0xE9, 0x62], TestContext.Current.CancellationToken);

        // Act
        var binary = await files.Refusal("read_file", new() { ["path"] = "a.bin" });
        var latin = await files.Refusal("read_file", new() { ["path"] = "latin.txt" });
        var large = await files.Refusal("read_file", new() { ["path"] = "large.txt" });

        // Assert
        binary.ShouldBe("'a.bin' is not UTF-8 text.");
        latin.ShouldBe("'latin.txt' is not UTF-8 text.");
        large.ShouldBe("'large.txt' is larger than 1 MiB.");
    }

    [Theory]
    [InlineData("missing.txt", "'missing.txt' does not exist.")]
    [InlineData("missing/a.txt", "'missing/a.txt' does not exist.")]
    [InlineData("directory", "'directory' is not a file.")]
    public async Task A_path_that_is_no_file_is_explained_without_the_path_on_this_machine(string path, string expected)
    {
        // Arrange
        using var files = new TestFiles().Add("directory/a.txt", "");

        // Act
        var refusal = await files.Refusal("read_file", new() { ["path"] = path });

        // Assert
        refusal.ShouldBe(expected);
    }

    [Theory]
    [InlineData("../secret.txt")]
    [InlineData("src/../../secret.txt")]
    [InlineData("/etc/passwd")]
    [InlineData("/workspace/../secret.txt")]
    [InlineData("/workspace-2/secret.txt")]
    [InlineData("")]
    public async Task Paths_outside_of_the_workspace_are_refused(string path)
    {
        // Arrange
        using var files = new TestFiles().Add("../secret.txt", "secret");

        // Act
        var refusal = await files.Refusal("read_file", new() { ["path"] = path });

        // Assert
        refusal.ShouldBe($"'{path}' is not a path in the workspace. Use one such as src/File.cs.");
    }

    [Theory]
    [InlineData(".git/config")]
    [InlineData("sub/.GIT/config")]
    public async Task The_data_of_git_cannot_be_read_or_changed(string path)
    {
        // Arrange
        using var files = new TestFiles().Add(path, "token");

        // Act
        var read = await files.Refusal("read_file", new() { ["path"] = path });
        var write = await files.Refusal("write_file", new() { ["path"] = path, ["text"] = "x" });

        // Assert
        read.ShouldBe("The data of Git is not available.");
        write.ShouldBe("The data of Git is not available.");
    }

    [Fact(SkipType = typeof(PlatformProbes), SkipUnless = nameof(PlatformProbes.IsLinux), Skip = PlatformProbes.NotLinuxReason)]
    public async Task Links_are_never_followed()
    {
        // Arrange
        using var files = new TestFiles().Add("../outside/secret.txt", "secret").Add("a.txt", "secret");
        File.CreateSymbolicLink(files.At("file"), files.At("../outside/secret.txt"));
        Directory.CreateSymbolicLink(files.At("directory"), files.At("../outside"));

        // Act
        var file = await files.Refusal("read_file", new() { ["path"] = "file" });
        var below = await files.Refusal("read_file", new() { ["path"] = "directory/secret.txt" });
        var write = await files.Refusal("write_file", new() { ["path"] = "directory/new.txt", ["text"] = "x" });
        var directory = await files.Refusal("list_files", new() { ["path"] = "directory" });
        var list = await files.Call("list_files", []);
        var found = await files.Call("search_files", new() { ["pattern"] = "secret" });

        // Assert
        new[] { file, below, write, directory }.ShouldAllSatisfy(static refusal => refusal.ShouldEndWith("leads through a link, which is not followed.", StringComparison.Ordinal));
        list.ShouldBe("a.txt");
        found.ShouldBe("a.txt:1: secret");
    }

    [Fact(SkipType = typeof(PlatformProbes), SkipUnless = nameof(PlatformProbes.IsLinux), Skip = PlatformProbes.NotLinuxReason)]
    public async Task A_pipe_does_not_block_the_tools()
    {
        // Arrange
        using var files = new TestFiles().Add("a.txt", "x");
        using var process = Process.Start("mkfifo", files.At("pipe"));
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);

        // Act
        var read = await files.Refusal("read_file", new() { ["path"] = "pipe" });
        var write = await files.Refusal("write_file", new() { ["path"] = "pipe", ["text"] = "x" });
        var found = await files.Call("search_files", new() { ["pattern"] = "x" });

        // Assert
        read.ShouldBe("'pipe' is not an ordinary file that can be read.");
        write.ShouldBe("'pipe' is not an ordinary file that can be read.");
        found.ShouldBe("a.txt:1: x\n(Not searched, because they are no text or too large: 1 file.)");
    }

    [Fact]
    public async Task The_data_of_git_is_never_listed_or_searched()
    {
        // Arrange
        using var files = new TestFiles().Add(".git", "gitdir: /home/someone").Add("sub/.GIT/config", "gitdir").Add("a.txt", "x");
        files.Workspace = new AgentWorkspace(files.Root) { HiddenDirectories = ["bin"] };

        // Act
        var list = await files.Call("list_files", []);
        var found = await files.Call("search_files", new() { ["pattern"] = "gitdir" });

        // Assert
        list.ShouldBe("a.txt");
        found.ShouldBe("No lines match.");
    }

    [Fact]
    public async Task Arguments_without_a_value_count_as_missing()
    {
        // Arrange
        using var files = new TestFiles().Add("a.txt", "x");
        using var json = JsonDocument.Parse("null");

        // Act
        var list = await files.Call("list_files", new() { ["path"] = null, ["name"] = json.RootElement });
        Func<Task> read = async () => await files.Call("read_file", new() { ["path"] = null });
        Func<Task> edit = async () => await files.Call("edit_file", new() { ["path"] = "a.txt", ["oldText"] = "x", ["newText"] = null });

        // Assert
        list.ShouldBe("a.txt");
        var readException = await read.ShouldThrow<ArgumentException>();
        readException.Message.ShouldContain("'path'", StringComparison.Ordinal);
        var editException = await edit.ShouldThrow<ArgumentException>();
        editException.Message.ShouldContain("'newText'", StringComparison.Ordinal);
        files.Text("a.txt").ShouldBe("x");
    }

    [Fact]
    public async Task Lines_are_counted_like_other_tools_count_them()
    {
        // Arrange
        using var files = new TestFiles().Add("a.txt", "one\f\u0085\u2028 still one\r\ntwo\n");

        // Act
        var found = await files.Call("search_files", new() { ["pattern"] = "two" });
        var edit = await files.Call("edit_file", new() { ["path"] = "a.txt", ["oldText"] = "two", ["newText"] = "three" });

        // Assert
        found.ShouldBe("a.txt:2: two");
        edit.ShouldBe("Changed 'a.txt' at line 2.");
    }

    [Fact]
    public async Task A_canceled_search_stops_inside_of_a_file()
    {
        // Arrange
        using var files = new TestFiles().Add("a.txt", string.Concat(Enumerable.Repeat(string.Concat(Enumerable.Repeat("abbab", 200)) + "\n", 1000)));
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
        var search = AgentTools.ForReading(files.Workspace).Where(static tool => tool.Name == "search_files").ShouldHaveSingleItem();
        Func<Task> call = async () => await search.InvokeAsync(new() { ["pattern"] = "[ab]*a[ab]{900}c" }, cancel.Token);

        // Act, Assert
        await call.ShouldThrowAssignableTo<OperationCanceledException>();
    }

    [Fact]
    public async Task Only_the_start_of_a_very_long_line_is_searched()
    {
        // Arrange
        using var files = new TestFiles().Add("a.txt", new string('a', 19_999) + "b\n" + new string('a', 20_000) + "b");

        // Act
        var found = await files.Call("search_files", new() { ["pattern"] = "a[ab]{4000}b" });

        // Assert
        var lines = found.Split('\n');
        lines.Length.ShouldBe(2);
        lines[0].ShouldStartWith("a.txt:1: aaa", StringComparison.Ordinal);
        lines[1].ShouldBe("(Lines of which only the first 20000 characters were searched: 1.)");
    }

    [Fact(SkipType = typeof(PlatformProbes), SkipUnless = nameof(PlatformProbes.IsLinux), Skip = PlatformProbes.NotLinuxReason)]
    [UnsupportedOSPlatform("windows")]
    public async Task Directories_that_cannot_be_read_are_mentioned()
    {
        // Arrange
        using var files = new TestFiles().Add("a.txt", "x").Add("closed/b.txt", "x");
        using var closed = new ClosedDirectory(files.At("closed"));

        // Act
        var list = await files.Call("list_files", []);
        var found = await files.Call("search_files", new() { ["pattern"] = "y" });

        // Assert
        list.ShouldBe("a.txt\n(Directories that cannot be read: 1.)");
        found.ShouldBe("No lines match.\n(Directories that cannot be read: 1.)");
    }

    [Fact(SkipType = typeof(PlatformProbes), SkipUnless = nameof(PlatformProbes.IsLinux), Skip = PlatformProbes.NotLinuxReason)]
    public async Task Directories_that_are_nested_too_deep_do_not_break_the_tools()
    {
        // Arrange
        using var files = new TestFiles().Add("a.txt", "x");
        using var process = Process.Start(new ProcessStartInfo("sh", ["-c", "n=$(printf '%0200d' 0); i=0; while [ $i -lt 30 ]; do mkdir $n && cd -P $n; i=$((i+1)); done"]) { WorkingDirectory = files.Root }).ShouldNotBeNull();
        await process.WaitForExitAsync(TestContext.Current.CancellationToken);

        // Act
        var list = await files.Call("list_files", []);

        // Assert
        process.ExitCode.ShouldBe(0);
        list.ShouldBe("a.txt\n(Directories that cannot be read: 1.)");
        using var remove = Process.Start("rm", ["-r", files.At(new string('0', 200))]);
        await remove.WaitForExitAsync(TestContext.Current.CancellationToken);
    }

    [Fact(SkipType = typeof(PlatformProbes), SkipUnless = nameof(PlatformProbes.IsLinux), Skip = PlatformProbes.NotLinuxReason)]
    public async Task A_name_with_a_backslash_does_not_look_like_another_path()
    {
        // Arrange
        using var files = new TestFiles().Add("src\\a.cs", "x");

        // Act
        var list = await files.Call("list_files", []);

        // Assert
        list.ShouldBe("src\\a.cs");
    }

    [Fact]
    public async Task Too_many_files_are_refused()
    {
        // Arrange
        using var files = new TestFiles().Add("a/1.txt", "").Add("a/2.txt", "").Add("b.txt", "");

        // Act
        Action all = () => WorkspaceFiles.In(files.Workspace, files.Root, 3, TestContext.Current.CancellationToken);
        var some = WorkspaceFiles.In(files.Workspace, files.At("a"), 3, TestContext.Current.CancellationToken);

        // Assert
        all.ShouldThrow<AgentToolException>().Message.ShouldBe("There are more than 3 files and directories. Narrow the path.");
        some.Files.Count.ShouldBe(2);
    }

    [Theory]
    [InlineData("")]
    [InlineData(".")]
    [InlineData("./")]
    [InlineData("/workspace")]
    [InlineData("/workspace/")]
    public async Task The_root_has_several_names(string path)
    {
        // Arrange
        using var files = new TestFiles().Add("a.txt", "");

        // Act
        var list = await files.Call("list_files", new() { ["path"] = path });

        // Assert
        list.ShouldBe("a.txt");
    }

    [Fact]
    public async Task A_missing_directory_is_explained()
    {
        // Arrange
        using var files = new TestFiles().Add("a.txt", "");

        // Act
        var missing = await files.Refusal("list_files", new() { ["path"] = "src" });
        var file = await files.Refusal("search_files", new() { ["path"] = "a.txt", ["pattern"] = "x" });

        // Assert
        missing.ShouldBe("There is no directory 'src'.");
        file.ShouldBe("There is no directory 'a.txt'.");
    }

    [Fact(SkipType = typeof(PlatformProbes), SkipUnless = nameof(PlatformProbes.IsLinux), Skip = PlatformProbes.NotLinuxReason)]
    [UnsupportedOSPlatform("windows")]
    public async Task A_file_without_permission_is_explained_without_the_path_on_this_machine()
    {
        // Arrange
        using var files = new TestFiles().Add("a.txt", "x");
        File.SetUnixFileMode(files.At("a.txt"), UnixFileMode.None);

        // Act
        var refusal = await files.Refusal("read_file", new() { ["path"] = "a.txt" });

        // Assert
        refusal.ShouldBe("'a.txt' is not an ordinary file that can be read.");
    }
}
