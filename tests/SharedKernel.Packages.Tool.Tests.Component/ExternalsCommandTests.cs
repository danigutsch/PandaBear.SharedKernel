using System.Runtime.Versioning;
using System.Security.Cryptography;

namespace SharedKernel.Packages.Tool.Tests.Component;

/// <summary>Tests the <c>externals</c> command: its output, its exit codes, and that it changes nothing without <c>--execute</c>.</summary>
[Trait(TestTraitNames.CapabilityName, "Packages")]
public sealed class ExternalsCommandTests : IDisposable
{
    private readonly ExternalsHarness _harness = new();

    /// <inheritdoc />
    public void Dispose() => _harness.Dispose();

    [Fact]
    public async Task By_default_the_pending_entries_are_listed_and_nothing_is_installed()
    {
        // Arrange
        _harness.Configure("""
            {
              "version": 1,
              "archives": [{ "target": "share/tool", "url": "https://assets.test/a", "sha256": "DIGEST", "treeSha256": "DIGEST" }],
              "executables": [{ "target": "bin/tool", "url": "https://assets.test/b", "sha256": "DIGEST", "installedSha256": "DIGEST", "format": "raw" }]
            }
            """.Replace("DIGEST", new string('a', 64), StringComparison.Ordinal));

        // Act
        var run = await _harness.Run();

        // Assert
        run.ExitCode.ShouldBe(1);
        run.Error.ShouldBe(string.Empty);
        run.Output.ShouldBe("archive: install share/tool\nexecutable: install bin/tool\nPreview only. Pass --execute to install.\n");
        Directory.EnumerateFileSystemEntries(_harness.Home).ShouldBeEmpty();
    }

    [Fact]
    public async Task Execute_installs_and_a_repeated_preview_has_nothing_pending()
    {
        // Arrange
        await _harness.Bundle("share/tool");

        // Act
        var execute = await _harness.Run("--execute");
        var preview = await _harness.Run();

        // Assert
        execute.ExitCode.ShouldBe(0);
        execute.Error.ShouldBe(string.Empty);
        execute.Output.ShouldBe("archive: install share/tool: installed\nAll 1 declared external assets are installed.\n");
        preview.ExitCode.ShouldBe(0);
        preview.Output.ShouldBe("All 1 declared external assets are installed.\n");
        Path.Combine(_harness.Home, "share", "tool", "file.txt").ShouldExistAsFile();
    }

    [Fact]
    public async Task Execute_fails_when_an_entry_is_still_pending_and_installs_the_others()
    {
        // Arrange
        await _harness.Bundle("share/tampered", valid: false);
        await _harness.Bundle("share/tool");

        // Act
        var run = await _harness.Run("--execute");

        // Assert
        run.ExitCode.ShouldBe(2);
        run.Output.ShouldBe(
            "archive: install share/tampered: failed: The bundled file does not match its pinned digest.\n"
            + "archive: install share/tool: installed\n"
            + "archive: still needed: install share/tampered\n");
    }

    [Fact]
    public async Task The_preview_reports_a_target_that_cannot_take_the_entry_as_an_error()
    {
        // Arrange
        await _harness.Bundle("tool");
        await File.WriteAllTextAsync(Path.Combine(_harness.Home, "tool"), "file", TestContext.Current.CancellationToken);

        // Act
        var run = await _harness.Run();

        // Assert
        run.ExitCode.ShouldBe(2);
        run.Output.ShouldBe(string.Empty);
        run.Error.ShouldBe("archive: tool: The target is a file; an archive needs a directory.\n");
    }

    [Fact]
    public async Task Execute_reports_a_target_that_cannot_take_the_entry_as_its_outcome()
    {
        // Arrange
        await _harness.Bundle("tool");
        await File.WriteAllTextAsync(Path.Combine(_harness.Home, "tool"), "file", TestContext.Current.CancellationToken);

        // Act
        var run = await _harness.Run("--execute");

        // Assert
        run.ExitCode.ShouldBe(2);
        run.Error.ShouldBe(string.Empty);
        run.Output.ShouldBe(
            "archive: replace tool: failed: The target is a file; an archive needs a directory.\narchive: still needed: replace tool\n");
    }

    [Fact]
    public async Task An_occupied_target_is_announced_and_its_tree_is_kept_at_the_printed_path()
    {
        // Arrange
        await _harness.Bundle("tool");
        var target = Path.Combine(_harness.Home, "tool");
        Directory.CreateDirectory(target);
        await File.WriteAllTextAsync(Path.Combine(target, "letter.txt"), "unrelated", TestContext.Current.CancellationToken);

        // Act
        var preview = await _harness.Run();
        var execute = await _harness.Run("--execute");
        var previous = Directory.GetDirectories(_harness.Home, "tool.previous-*").ShouldHaveSingleItem();

        // Assert
        preview.ExitCode.ShouldBe(1);
        preview.Output.ShouldBe("archive: replace tool\nPreview only. Pass --execute to install.\n");
        execute.ExitCode.ShouldBe(0);
        execute.Output.ShouldBe($"archive: replace tool: installed; previous tree kept at {previous}\nAll 1 declared external assets are installed.\n");
        Path.Combine(previous, "letter.txt").ShouldExistAsFile();
    }

    [Fact]
    public async Task An_existing_executable_is_announced_as_replaced()
    {
        // Arrange
        _harness.Configure("""{"version":1,"executables":[{"target":"tool","url":"https://assets.test/b","sha256":"DIGEST","installedSha256":"DIGEST","format":"raw"}]}"""
            .Replace("DIGEST", new string('a', 64), StringComparison.Ordinal));
        await File.WriteAllTextAsync(Path.Combine(_harness.Home, "tool"), "previous", TestContext.Current.CancellationToken);

        // Act
        var run = await _harness.Run();

        // Assert
        run.Output.ShouldBe("executable: replace tool\nPreview only. Pass --execute to install.\n");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("/")]
    [InlineData("relative")]
    public async Task Without_a_usable_user_profile_the_home_directory_must_be_given(string? profile)
    {
        // Arrange
        await _harness.Bundle("share/tool");
        var host = new PackageHost(new ExecutableMap(static _ => null), ScriptedProcessRunner.InOrder(), ScriptedProcessRunner.InOrder(), profile);
        var command = ExternalsCommand.Create(_harness.Repository, host);

        // Act
        var unknown = await ExternalsHarness.Invoke(command);
        var given = await ExternalsHarness.Invoke(command, "--home", _harness.Home);

        // Assert
        unknown.ExitCode.ShouldBe(2);
        unknown.Output.ShouldBe(string.Empty);
        unknown.Error.ShouldBe("The user profile directory is unknown. Pass --home <path>.\n");
        given.ExitCode.ShouldBe(1);
    }

    [Fact(SkipUnless = nameof(UnixTools.IsAvailable), SkipType = typeof(UnixTools), Skip = UnixTools.UnavailableReason)]
    [UnsupportedOSPlatform("windows")]
    public async Task Execute_decompresses_with_the_program_on_the_path()
    {
        // Arrange
        await _harness.Bundle("tool", format: "tar.xz");
        var decoder = Path.Combine(_harness.Repository, "programs", "xz");
        FakeExecutable.WriteScript(decoder, "[ \"$1\" = -dc ] && [ \"$(dirname \"$2\")\" -ef . ] && exec cat \"$2\"\n");
        var host = new PackageHost(
            new ExecutableMap(name => name == "xz" ? decoder : null), ScriptedProcessRunner.InOrder(), ScriptedProcessRunner.InOrder(), _harness.Home);
        var command = ExternalsCommand.Create(_harness.Repository, host);

        // Act
        var run = await ExternalsHarness.Invoke(command, "--execute");

        // Assert
        run.Output.ShouldBe("archive: install tool: installed\nAll 1 declared external assets are installed.\n");
        run.ExitCode.ShouldBe(0);
    }

    [Theory]
    [InlineData]
    [InlineData("--execute")]
    public async Task A_missing_configuration_fails(params string[] arguments)
    {
        // Act
        var run = await _harness.Run(arguments);

        // Assert
        run.ExitCode.ShouldBe(2);
        run.Output.ShouldBe(string.Empty);
        run.Error.ShouldBe(".config/sharedkernel-externals.json does not exist.\n");
    }

    [Fact]
    public async Task An_invalid_configuration_fails_and_its_text_is_escaped()
    {
        // Arrange
        _harness.Configure("""{"version":1,"archives":[{"target":"../\u001b[31m","url":"https://assets.test/a","sha256":"0","treeSha256":"0"}]}""");

        // Act
        var run = await _harness.Run("--execute");

        // Assert
        run.ExitCode.ShouldBe(2);
        run.Error.ShouldContain("$.archives[0].target must be a relative path", StringComparison.Ordinal);
        run.Error.ShouldNotContain("\u001b", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Root_defaults_to_the_working_directory_and_home_to_the_user_profile()
    {
        // Arrange
        await _harness.Bundle("share/tool");

        // Act
        var run = await _harness.RunExactly("externals", "--execute");

        // Assert
        run.ExitCode.ShouldBe(0);
        Path.Combine(_harness.Home, "share", "tool").ShouldExistAsDirectory();
    }

    [Fact]
    public async Task A_relative_home_resolves_from_the_working_directory()
    {
        // Arrange
        await _harness.Bundle("share/tool");
        Directory.CreateDirectory(Path.Combine(_harness.Repository, "target"));

        // Act
        var run = await _harness.RunExactly("externals", "--home", "target", "--execute");

        // Assert
        run.ExitCode.ShouldBe(0);
        Path.Combine(_harness.Repository, "target", "share", "tool").ShouldExistAsDirectory();
    }

    [Fact]
    public async Task A_home_that_does_not_exist_fails()
    {
        // Arrange
        await _harness.Bundle("share/tool");
        var missing = Path.Combine(_harness.Repository, "missing");

        // Act
        var run = await _harness.RunExactly("externals", "--home", missing, "--execute");

        // Assert
        run.ExitCode.ShouldBe(2);
        run.Error.ShouldBe($"--home is not an existing directory: {missing}\n");
        missing.ShouldNotExistAsDirectory();
    }

    [Theory]
    [InlineData("", "--home requires a directory path.")]
    [InlineData(" ", "--home requires a directory path.")]
    [InlineData("a\0b", "--home path contains a null character.")]
    public async Task A_home_without_a_usable_path_is_a_command_line_error(string home, string error)
    {
        // Act
        var run = await _harness.RunExactly("externals", "--home", home);

        // Assert
        run.ExitCode.ShouldBe(1);
        run.Error.ShouldContain(error, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Execute_downloads_an_entry_without_a_bundled_file()
    {
        // Arrange
        var content = "program"u8.ToArray();
        var sha256 = Convert.ToHexString(SHA256.HashData(content));
        _harness.Configure($$"""{"version":1,"executables":[{"target":"bin/tool","url":"https://assets.test/tool","sha256":"{{sha256}}","installedSha256":"{{sha256}}","format":"raw"}]}""");
        var host = new PackageHost(new ExecutableMap(static _ => null), ScriptedProcessRunner.InOrder(), ScriptedProcessRunner.InOrder(), _harness.Home);
        var command = ExternalsCommand.Create(_harness.Repository, host, () => new HttpClient(new StaticContentHandler(content)));

        // Act
        var run = await ExternalsHarness.Invoke(command, "--execute");
        var installed = await File.ReadAllBytesAsync(Path.Combine(_harness.Home, "bin", "tool"), TestContext.Current.CancellationToken);

        // Assert
        run.ExitCode.ShouldBe(0);
        run.Output.ShouldStartWith("executable: install bin/tool: installed\n", StringComparison.Ordinal);
        installed.ShouldBe(content);
    }

    [Fact]
    public void The_download_client_has_no_time_limit_of_its_own_and_sends_a_generic_name()
    {
        // Act
        using var client = PackageHttp.CreateDownloadClient();

        // Assert
        client.Timeout.ShouldBe(Timeout.InfiniteTimeSpan);
        client.DefaultRequestHeaders.UserAgent.ToString().ShouldBe(PackageHttp.UserAgent);
    }
}
