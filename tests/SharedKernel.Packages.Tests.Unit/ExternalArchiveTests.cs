using System.Globalization;
using System.Net;
using System.Runtime.Versioning;
using System.Text.Json.Nodes;
using static SharedKernel.Packages.Tests.Unit.ExternalSamples;

namespace SharedKernel.Packages.Tests.Unit;

/// <summary>Tests how the engine plans and installs pinned archives as directory trees.</summary>
[Trait(TestTraitNames.CapabilityName, "Packages")]
public sealed class ExternalArchiveTests : IDisposable
{
    private const string Share = ".local/share/tool";

    private static readonly ArchiveItem[] Rearranged = [new("bin/run", "static run", Executable: true), new("readme.txt", "read me")];

    private readonly ExternalsScenario _scenario = new();

    /// <inheritdoc />
    public void Dispose() => _scenario.Dispose();

    [Fact]
    public async Task The_second_plan_after_an_installation_is_empty_and_sends_no_request()
    {
        // Arrange
        await _scenario.ToolArchive(Share);
        var first = await _scenario.Plan();
        var requestsAfterFirstPlan = _scenario.Downloads.Requests.Count;

        // Act
        var report = await _scenario.Apply();
        var second = await _scenario.Plan();
        var repeated = await _scenario.Apply();

        // Assert
        first.ShouldBePending(Share);
        first.DeclaredCount.ShouldBe(1);
        requestsAfterFirstPlan.ShouldBe(0);
        report.ShouldHaveInstalled(Share);
        second.Pending.ShouldBeEmpty();
        repeated.ShouldHaveInstalled();
        _scenario.Downloads.Requests.ShouldBe(["tool"]);
        _scenario.HomePaths.ShouldBe([".local", ".local/share", Share, Share + "/bin", Share + "/bin/run", Share + "/readme.txt"]);
    }

    [Fact]
    public async Task A_download_that_differs_from_its_pin_leaves_the_previous_installation_untouched()
    {
        // Arrange
        await _scenario.ToolArchive(Share);
        Write(_scenario.Target(Share), new ArchiveItem("version", "0.9"));
        _scenario.Downloads.Serve("tool", TarGzip(new ArchiveItem("tool-1.0/readme.txt", "tampered")));

        // Act
        var report = await _scenario.Apply();

        // Assert
        report.ShouldHaveFailed("does not match its pinned digest");
        _scenario.HomePaths.ShouldBe([".local", ".local/share", Share, Share + "/version"]);
    }

    [Fact]
    public async Task An_extracted_tree_that_differs_from_its_pin_is_not_installed_and_leaves_no_staging_directory()
    {
        // Arrange
        var entry = await _scenario.ToolArchive(Share);
        entry["treeSha256"] = new string('0', 64);

        // Act
        var report = await _scenario.Apply();

        // Assert
        report.ShouldHaveFailed(await ExternalsScenario.ToolTreeSha256());
        _scenario.HomePaths.ShouldBe([".local", ".local/share"]);
    }

    [Fact]
    public async Task A_changed_tree_is_pending_and_replaced_as_a_whole()
    {
        // Arrange
        await _scenario.ToolArchive(Share);
        await _scenario.Apply();
        await File.WriteAllTextAsync(Path.Combine(_scenario.Target(Share), "readme.txt"), "changed", TestContext.Current.CancellationToken);
        Write(_scenario.Target(Share), new ArchiveItem("added", "added"));

        // Act
        var drift = await _scenario.Plan();
        var report = await _scenario.Apply();

        // Assert
        drift.ShouldBePending(Share);
        report.ShouldHaveInstalled(Share);
        Path.Combine(_scenario.Target(Share), "added").ShouldNotExistAsFile();
        Path.Combine(_scenario.Previous(Share), "added").ShouldExistAsFile();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_tree_in_an_accepted_layout_is_not_pending(bool lowercase)
    {
        // Arrange
        var entry = await _scenario.ToolArchive(Share);
        var accepted = await TreeSha256(Rearranged);
        entry["acceptedTreeSha256"] = new JsonArray(new string('0', 64), lowercase ? accepted.ToLowerInvariant() : accepted);
        await _scenario.Apply();
        Write(_scenario.Target(Share), Rearranged);

        // Act
        var plan = await _scenario.Plan();
        var report = await _scenario.Apply();

        // Assert
        plan.Pending.ShouldBeEmpty();
        report.ShouldHaveInstalled();
        _scenario.HomePaths.ShouldBe([".local", ".local/share", Share, Share + "/bin", Share + "/bin/run", Share + "/readme.txt"], "No previous tree is left behind.");
    }

    [Fact]
    public async Task The_pinned_tree_stays_installed_beside_accepted_layouts()
    {
        // Arrange
        var entry = await _scenario.ToolArchive(Share);
        entry["acceptedTreeSha256"] = new JsonArray(await TreeSha256(Rearranged));

        // Act
        var report = await _scenario.Apply();

        // Assert
        report.ShouldHaveInstalled(Share);
    }

    [Fact]
    public async Task A_change_that_no_accepted_layout_lists_is_replaced()
    {
        // Arrange
        var entry = await _scenario.ToolArchive(Share);
        entry["acceptedTreeSha256"] = new JsonArray(await TreeSha256(Rearranged));
        await _scenario.Apply();
        Write(_scenario.Target(Share), [.. Rearranged, new ArchiveItem("added", "added")]);

        // Act
        var plan = await _scenario.Plan();
        var report = await _scenario.Apply();

        // Assert
        plan.ShouldBePending(Share);
        plan.Pending[0].Replaces.ShouldBeTrue();
        report.ShouldHaveInstalled(Share);
        Path.Combine(_scenario.Previous(Share), "added").ShouldExistAsFile();
    }

    [Fact]
    public async Task An_extracted_tree_that_equals_only_an_accepted_layout_is_not_installed()
    {
        // Arrange
        var entry = await _scenario.ToolArchive(Share);
        var extracted = await ExternalsScenario.ToolTreeSha256();
        entry["treeSha256"] = await TreeSha256(Rearranged);
        entry["acceptedTreeSha256"] = new JsonArray(extracted);

        // Act
        var report = await _scenario.Apply();

        // Assert
        report.ShouldHaveFailed($"The extracted tree does not match its pinned treeSha256; its digest is {extracted}.");
        _scenario.HomePaths.ShouldBe([".local", ".local/share"]);
    }

    [Fact]
    public async Task An_accepted_layout_is_compared_without_the_ignored_files()
    {
        // Arrange
        var entry = await _scenario.ToolArchive(Share);
        entry["ignoredFiles"] = new JsonArray("log.txt");
        entry["acceptedTreeSha256"] = new JsonArray(await TreeSha256(Rearranged));
        await _scenario.Apply();
        Write(_scenario.Target(Share), [.. Rearranged, new ArchiveItem("log.txt", "started")]);

        // Act
        var plan = await _scenario.Plan();

        // Assert
        plan.Pending.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_ignored_regular_file_does_not_make_the_tree_pending()
    {
        // Arrange
        var entry = await _scenario.ToolArchive(Share);
        entry["ignoredFiles"] = new JsonArray("log.txt");
        await _scenario.Apply();
        Write(_scenario.Target(Share), new ArchiveItem("log.txt", "started"));

        // Act
        var plan = await _scenario.Plan();

        // Assert
        plan.Pending.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_directory_at_an_ignored_path_makes_the_tree_pending()
    {
        // Arrange
        var entry = await _scenario.ToolArchive(Share);
        entry["ignoredFiles"] = new JsonArray("log.txt");
        await _scenario.Apply();
        Directory.CreateDirectory(Path.Combine(_scenario.Target(Share), "log.txt"));

        // Act
        var plan = await _scenario.Plan();

        // Assert
        plan.ShouldBePending(Share);
    }

    [SymbolicLinkFact]
    public async Task A_link_at_an_ignored_path_makes_the_tree_pending()
    {
        // Arrange
        var entry = await _scenario.ToolArchive(Share);
        entry["ignoredFiles"] = new JsonArray("log.txt");
        await _scenario.Apply();
        Write(_scenario.Target(Share), new ArchiveItem("log.txt", Link: "readme.txt"));

        // Act
        var plan = await _scenario.Plan();

        // Assert
        plan.ShouldBePending(Share);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("tar")]
    public async Task An_uncompressed_archive_is_installed(string? format)
    {
        // Arrange
        var file = new ArchiveItem("file.txt", "content");
        _scenario.Archive(Share, Tar(file), await TreeSha256(file))["format"] = format;

        // Act
        var report = await _scenario.Apply();

        // Assert
        report.ShouldHaveInstalled(Share);
        _scenario.Decoder.Runs.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("xz", null)]
    [InlineData("xz", "tar.xz")]
    [InlineData("bzip2", null)]
    [InlineData("bzip2", "tar.bz2")]
    public async Task An_archive_without_a_built_in_decoder_is_decoded_by_the_external_program(string program, string? format)
    {
        // Arrange
        var content = program == "xz" ? Xz : Bzip2;
        var file = new ArchiveItem("file.txt", "content");
        _scenario.Decoder.Decodes(content, Tar(file));
        _scenario.Archive(Share, content, await TreeSha256(file))["format"] = format;

        // Act
        var report = await _scenario.Apply();

        // Assert
        report.ShouldHaveInstalled(Share);
        var run = _scenario.Decoder.Runs.ShouldHaveSingleItem();
        run.StartInfo.FileName.ShouldBe(ExternalsScenario.Program(program));
        run.StartInfo.UseShellExecute.ShouldBeFalse();
        run.StartInfo.ArgumentList[0].ShouldBe("-dc");
        run.MaxOutputBytes.ShouldBe(1024L * 1024 * 1024);
        Path.GetDirectoryName(run.StartInfo.ArgumentList[1]).ShouldBe(run.StartInfo.WorkingDirectory);
        run.StartInfo.WorkingDirectory.ShouldNotExistAsDirectory("The decoded content must not outlive the installation.");
    }

    [Fact]
    public async Task Content_that_differs_from_its_pin_never_reaches_the_external_program()
    {
        // Arrange
        _scenario.Archive(Share, Xz, new string('0', 64));
        _scenario.Downloads.Serve("tool", [.. Xz, 0x02]);

        // Act
        var report = await _scenario.Apply();

        // Assert
        report.ShouldHaveFailed("does not match its pinned digest");
        _scenario.Decoder.Runs.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_failing_decoder_fails_the_entry_and_names_the_program()
    {
        // Arrange
        _scenario.Archive(Share, Xz, new string('0', 64));

        // Act
        var report = await _scenario.Apply();

        // Assert
        report.ShouldHaveFailed("xz failed with exit code 1. unexpected end of input");
        _scenario.HomePaths.ShouldBeEmpty();
        var directory = _scenario.Decoder.Runs.ShouldHaveSingleItem().StartInfo.WorkingDirectory;
        directory.ShouldNotBeEmpty();
        directory.ShouldNotExistAsDirectory("A failed run must not leave its temporary directory.");
    }

    [Fact]
    public async Task Decoded_content_over_the_limit_fails_the_entry_and_leaves_nothing_behind()
    {
        // Arrange
        var file = new ArchiveItem("file.txt", "content");
        var tar = Tar(file);
        _scenario.Limits = ExternalLimits.Default with { ExpandedBytes = tar.Length - 1 };
        _scenario.Decoder.Decodes(Xz, tar);
        _scenario.Archive(Share, Xz, await TreeSha256(file));

        // Act
        var report = await _scenario.Apply();

        // Assert
        report.ShouldHaveFailed("xz did not decompress the asset: The process wrote more output than the limit allows.");
        _scenario.HomePaths.ShouldBeEmpty();
        var directory = _scenario.Decoder.Runs.ShouldHaveSingleItem().StartInfo.WorkingDirectory;
        directory.ShouldNotBeEmpty();
        directory.ShouldNotExistAsDirectory("A stopped run must not leave its temporary directory.");
    }

    [Fact]
    public async Task A_decoder_that_runs_too_long_fails_the_entry()
    {
        // Arrange
        _scenario.Archive(Share, Xz, new string('0', 64));
        _scenario.Decoder.Failure = new TimeoutException("The process did not finish within 600 seconds.");

        // Act
        var report = await _scenario.Apply();

        // Assert
        report.ShouldHaveFailed("xz did not decompress the asset: The process did not finish within 600 seconds.");
        _scenario.HomePaths.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_missing_decoder_is_no_problem_in_the_plan_and_fails_only_its_entry_without_a_download()
    {
        // Arrange
        _scenario.Archive(".local/share/packed", Xz, new string('0', 64))["format"] = "tar.xz";
        await _scenario.ToolArchive(Share);
        _scenario.Programs.Set("xz", null);

        // Act
        var plan = await _scenario.Plan();
        var report = await _scenario.Apply();

        // Assert
        plan.ShouldBePending(".local/share/packed", Share);
        report.Outcomes.Select(static outcome => outcome.Installed).ToArray().ShouldBe([false, true]);
        report.Outcomes[0].Detail.ShouldBe("xz was not found on PATH; it is required to decompress this asset.");
        report.Remaining.ShouldBePending(".local/share/packed");
        _scenario.Downloads.Requests.ShouldBe(["tool"]);
    }

    [Fact]
    public async Task A_missing_decoder_for_an_undeclared_format_fails_the_entry_after_the_content_shows_it()
    {
        // Arrange
        _scenario.Archive(Share, Xz, new string('0', 64));
        _scenario.Programs.Set("xz", null);

        // Act
        var report = await _scenario.Apply();

        // Assert
        report.ShouldHaveFailed("xz was not found on PATH");
        _scenario.Decoder.Runs.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(0, "a/b/file.txt")]
    [InlineData(1, "b/file.txt")]
    [InlineData(2, "file.txt")]
    public async Task Leading_path_segments_are_stripped_as_declared(int strip, string installed)
    {
        // Arrange
        var content = TarGzip(new ArchiveItem("a/b/file.txt", "content"));
        _scenario.Archive(Share, content, await TreeSha256(new ArchiveItem(installed, "content")))["stripComponents"] = strip;

        // Act
        var report = await _scenario.Apply();

        // Assert
        report.ShouldHaveInstalled(Share);
        Path.Combine(_scenario.Target(Share), installed).ShouldExistAsFile();
    }

    [SymbolicLinkFact]
    public async Task A_symbolic_link_inside_the_tree_is_installed()
    {
        // Arrange
        ArchiveItem[] items = [new("bin/run", "run", Executable: true), new("latest", Link: "bin/run")];
        _scenario.Archive(Share, TarGzip(items), await TreeSha256(items));

        // Act
        var report = await _scenario.Apply();

        // Assert
        report.ShouldHaveInstalled(Share);
        new FileInfo(Path.Combine(_scenario.Target(Share), "latest")).LinkTarget.ShouldBe("bin/run");
    }

    [Fact]
    public async Task An_archive_entry_that_leaves_the_tree_is_rejected()
    {
        // Arrange
        _scenario.Archive(Share, TarGzip(new ArchiveItem("../escaped.txt", "content")), new string('0', 64));

        // Act
        var report = await _scenario.Apply();

        // Assert
        report.ShouldHaveFailed("'../escaped.txt' has an unsafe path");
        _scenario.HomePaths.ShouldBe([".local", ".local/share"]);
    }

    [Fact]
    public async Task A_file_at_a_directory_target_is_a_problem_and_stays()
    {
        // Arrange
        await _scenario.ToolArchive(Share);
        Write(_scenario.Home, new ArchiveItem(Share, "file"));

        // Act
        var plan = await _scenario.Plan();
        var report = await _scenario.Apply();

        // Assert
        plan.Pending.ShouldHaveSingleItem().Problem.ShouldBe("The target is a file; an archive needs a directory.");
        report.ShouldHaveFailed("The target is a file");
        _scenario.Target(Share).ShouldExistAsFile();
        _scenario.Downloads.Requests.ShouldBeEmpty();
    }

    [UnprivilegedUnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task An_installed_file_that_cannot_be_read_is_a_problem_and_the_tree_stays()
    {
        // Arrange
        await _scenario.ToolArchive(Share);
        await _scenario.Apply();
        File.SetUnixFileMode(Path.Combine(_scenario.Target(Share), "readme.txt"), UnixFileMode.None);

        // Act
        var report = await _scenario.Apply();

        // Assert
        report.ShouldHaveFailed("readme.txt");
        report.Remaining.Pending[0].Problem.ShouldNotBeNull();
        _scenario.Downloads.Requests.ShouldBe(["tool"]);
    }

    [Fact]
    public async Task An_unrelated_directory_at_the_target_is_announced_and_kept_at_the_reported_path()
    {
        // Arrange
        await _scenario.ToolArchive(Share);
        Write(_scenario.Target(Share), new ArchiveItem("documents/letter.txt", "unrelated"));

        // Act
        var plan = await _scenario.Plan();
        var report = await _scenario.Apply();
        var previous = _scenario.Previous(Share);
        var kept = await File.ReadAllTextAsync(Path.Combine(previous, "documents", "letter.txt"), TestContext.Current.CancellationToken);

        // Assert
        plan.Pending.ShouldHaveSingleItem().Replaces.ShouldBeTrue();
        report.ShouldHaveInstalled(Share);
        report.Outcomes[0].Asset.Replaces.ShouldBeTrue();
        report.Outcomes[0].Detail.ShouldBe("previous tree kept at " + previous);
        kept.ShouldBe("unrelated");
    }

    [Fact]
    public async Task An_absent_target_replaces_nothing()
    {
        // Arrange
        await _scenario.ToolArchive(Share);

        // Act
        var plan = await _scenario.Plan();
        var report = await _scenario.Apply();

        // Assert
        plan.Pending.ShouldHaveSingleItem().Replaces.ShouldBeFalse();
        report.Outcomes.ShouldHaveSingleItem().Detail.ShouldBeNull();
    }

    [Fact]
    public async Task A_home_directory_that_no_path_can_name_is_a_problem_of_the_entry()
    {
        // Arrange
        await _scenario.ToolArchive(Share);
        var configuration = await _scenario.Configuration();
        var engine = _scenario.Engine(home: _scenario.Home + "\0");

        // Act
        var plan = await engine.Plan(configuration, TestContext.Current.CancellationToken);
        var report = await engine.Apply(configuration, TestContext.Current.CancellationToken);

        // Assert
        plan.Pending.ShouldHaveSingleItem().Problem.ShouldNotBeNull();
        report.Outcomes.ShouldHaveSingleItem().Installed.ShouldBeFalse();
    }

    [Fact]
    public async Task A_repository_root_that_no_path_can_name_fails_the_entry()
    {
        // Arrange
        var entry = await _scenario.ToolArchive(Share);
        entry["localSource"] = "tool.tar.gz";
        var configuration = await _scenario.Configuration();
        var engine = _scenario.Engine(repository: _scenario.Repository + "\0");

        // Act
        var report = await engine.Apply(configuration, TestContext.Current.CancellationToken);

        // Assert
        report.Outcomes.ShouldHaveSingleItem().Installed.ShouldBeFalse();
        _scenario.HomePaths.ShouldBeEmpty();
    }

    [SymbolicLinkFact]
    public async Task A_link_at_an_archive_target_is_a_problem_and_is_not_followed()
    {
        // Arrange
        await _scenario.ToolArchive("tool");
        Write(_scenario.Home, [.. Tool.Select(static item => item with { Name = item.Name.Replace("tool-1.0", "elsewhere", StringComparison.Ordinal) })]);
        Directory.CreateSymbolicLink(_scenario.Target("tool"), "elsewhere");

        // Act
        var plan = await _scenario.Plan();
        var report = await _scenario.Apply();

        // Assert
        plan.Pending.ShouldHaveSingleItem().Problem.ShouldBe("Symbolic links are not followed in repository paths.");
        plan.Pending[0].Replaces.ShouldBeTrue();
        report.ShouldHaveFailed("Symbolic links are not followed");
        new DirectoryInfo(_scenario.Target("tool")).LinkTarget.ShouldBe("elsewhere");
        Directory.GetFileSystemEntries(_scenario.Home).Order(StringComparer.Ordinal).ToArray().ShouldBe([_scenario.Target("elsewhere"), _scenario.Target("tool")]);
        _scenario.HomePaths.ShouldContain("elsewhere/readme.txt");
        _scenario.Downloads.Requests.ShouldBeEmpty();
    }

    [SymbolicLinkFact]
    public async Task A_link_on_the_way_to_the_target_is_a_problem_and_is_not_followed()
    {
        // Arrange
        await _scenario.ToolArchive(Share);
        Directory.CreateDirectory(_scenario.Target("elsewhere"));
        Directory.CreateSymbolicLink(_scenario.Target(".local"), "elsewhere");

        // Act
        var report = await _scenario.Apply();

        // Assert
        report.ShouldHaveFailed("Symbolic links are not followed");
        _scenario.HomePaths.ShouldBe([".local", "elsewhere"]);
        _scenario.Downloads.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_failing_entry_does_not_stop_the_next_one()
    {
        // Arrange
        _scenario.Archive(".local/share/missing", [1], new string('0', 64))["url"] = "https://assets.test/unknown";
        await _scenario.ToolArchive(Share);
        _scenario.Archive(".local/share/slow", [1], new string('0', 64));
        _scenario.Downloads.Fail("slow", new TaskCanceledException());
        _scenario.Executable(".local/bin/run", "run"u8.ToArray(), "run"u8.ToArray());

        // Act
        var report = await _scenario.Apply();

        // Assert
        report.Outcomes.Select(static outcome => outcome.Installed).ToArray().ShouldBe([false, true, false, true]);
        report.Outcomes[0].Detail.ShouldContain(((int)HttpStatusCode.NotFound).ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        report.Outcomes[2].Detail.ShouldBe("The download did not finish within 10 minutes.");
        report.Remaining.ShouldBePending(".local/share/missing", ".local/share/slow");
    }

    [Fact]
    public async Task Cancellation_stops_the_run()
    {
        // Arrange
        await _scenario.ToolArchive(Share);
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        var configuration = await _scenario.Configuration();
        Func<Task> apply = async () => await _scenario.Engine().Apply(configuration, cancellation.Token);

        // Act
        await apply.ShouldThrow<OperationCanceledException>();
        var requests = _scenario.Downloads.Requests;

        // Assert
        requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_target_that_an_interrupted_replacement_moved_aside_is_pending_and_repaired()
    {
        // Arrange
        await _scenario.ToolArchive(Share);
        await _scenario.Apply();
        var aside = _scenario.Target(Share) + ".previous-" + Guid.NewGuid().ToString("N");
        Directory.Move(_scenario.Target(Share), aside);

        // Act
        var plan = await _scenario.Plan();
        var report = await _scenario.Apply();

        // Assert
        plan.ShouldBePending(Share);
        report.ShouldHaveInstalled(Share);
        aside.ShouldExistAsDirectory();
    }

    [Fact]
    public async Task A_bundled_archive_is_installed_without_a_download()
    {
        // Arrange
        var entry = await _scenario.ToolArchive(Share);
        entry["localSource"] = "files/tool.tar.gz";
        Directory.CreateDirectory(Path.Combine(_scenario.Repository, "files"));
        await File.WriteAllBytesAsync(Path.Combine(_scenario.Repository, "files", "tool.tar.gz"), TarGzip(Tool), TestContext.Current.CancellationToken);

        // Act
        var report = await _scenario.Apply();

        // Assert
        report.ShouldHaveInstalled(Share);
        _scenario.Downloads.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("tampered", "The bundled file does not match its pinned digest.")]
    [InlineData(null, "tool.tar.gz")]
    public async Task A_bundled_archive_that_differs_from_its_pin_or_is_missing_is_not_installed(string? content, string detail)
    {
        // Arrange
        var entry = await _scenario.ToolArchive(Share);
        entry["localSource"] = "tool.tar.gz";
        if (content is not null)
        {
            Write(_scenario.Repository, new ArchiveItem("tool.tar.gz", content));
        }

        // Act
        var report = await _scenario.Apply();

        // Assert
        report.ShouldHaveFailed(detail);
        _scenario.HomePaths.ShouldBeEmpty();
        _scenario.Downloads.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_entry_for_another_platform_is_neither_planned_nor_installed()
    {
        // Arrange
        var other = await _scenario.ToolArchive(".local/share/other");
        other["platform"] = "win-arm64";
        var current = await _scenario.ToolArchive(Share);
        current["platform"] = "linux-x64";
        _scenario.Executable(".local/bin/other", "run"u8.ToArray(), "run"u8.ToArray())["platform"] = "osx-x64";

        // Act
        var plan = await _scenario.Plan();
        var report = await _scenario.Apply();

        // Assert
        plan.ShouldBePending(Share);
        plan.DeclaredCount.ShouldBe(1);
        report.ShouldHaveInstalled(Share);
        _scenario.Downloads.Requests.ShouldBe(["tool"]);
    }
}
