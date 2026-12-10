using System.Net;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that an import uploads exactly the media of a folder, never touches the source and proves the server holds every file.</summary>
public sealed class ImmichImportTests
{
    [Fact]
    public async Task A_rehearsal_reads_and_reports_but_uploads_nothing()
    {
        using var f = new ImmichFixture();
        ImmichImportFiles.Seed(f);
        ImmichImportFiles.Camera(f);
        var before = ImmichSourceFiles.Snapshot(f.Source);
        var result = await ImmichImportFiles.Import(f, execute: false);
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("Scanned 3 media file(s); 1 not media and 0 link(s) left alone. 3 to upload, 0 already on the server, 0 only in its trash.", StringComparison.Ordinal);
        result.Output.ShouldContain("Rehearsed: 0 asset(s) on the server, nothing uploaded. Re-run with --execute.", StringComparison.Ordinal);
        f.Server.Uploads.ShouldBeEmpty();
        f.Server.Assets.ShouldBeEmpty();
        ImmichSourceFiles.Snapshot(f.Source).ShouldBe(before);
        f.Server.Logouts.ShouldBe(1);
    }

    [Fact]
    public async Task Execute_uploads_every_media_file_recursively_and_the_server_lists_exactly_those_checksums()
    {
        using var f = new ImmichFixture();
        ImmichImportFiles.Seed(f);
        var media = ImmichImportFiles.Camera(f);
        var before = ImmichSourceFiles.Snapshot(f.Source);
        var result = await ImmichImportFiles.Import(f, execute: true);
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("Imported: 0 -> 3 assets (+3); 3 created.", StringComparison.Ordinal);
        f.Server.Assets.Keys.Order(StringComparer.Ordinal).ToArray().ShouldBe([.. media.Values.Select(ImmichSourceFiles.ChecksumOf).Order(StringComparer.Ordinal)]);
        f.Server.Uploads.Count.ShouldBe(3);
        f.Server.Uploads.All(static upload => upload.Fields["deviceId"] == "test-device").ShouldBeTrue();
        f.Server.Uploads.Select(static upload => upload.Fields["deviceAssetId"]).ShouldBe(f.Server.UploadChecksums);
        f.Server.UploadChecksums.All(static checksum => checksum.Length == 40).ShouldBeTrue();
        f.Server.Uploads.Select(static upload => upload.FileName).Order(StringComparer.Ordinal).ToArray().ShouldBe(["IMG_0001.JPG", "IMG_0002.png", "MOV_0003.mov"]);
        f.Server.Uploads.All(static upload => upload.Fields["fileCreatedAt"] == "2020-05-17T08:30:00.000Z").ShouldBeTrue();
        ImmichSourceFiles.Snapshot(f.Source).ShouldBe(before);
        f.Server.Logouts.ShouldBe(f.Server.Logins);
    }

    [Fact]
    public async Task The_source_tree_is_byte_and_mtime_identical_and_the_command_has_no_way_to_delete()
    {
        using var f = new ImmichFixture();
        ImmichImportFiles.Seed(f);
        ImmichImportFiles.Camera(f);
        var before = ImmichSourceFiles.Snapshot(f.Source);
        foreach (var execute in new[] { false, true, true })
        {
            (await ImmichImportFiles.Import(f, execute)).ExitCode.ShouldBe(0);
            ImmichSourceFiles.Snapshot(f.Source).ShouldBe(before);
        }

        f.Server.Requests.Select(static r => r.Method).ShouldNotContain("DELETE");
        var deletion = await f.RunWith(ImmichFixture.Declaration, ["photos", "import", "--site", "{site}", "--source", f.Source, "--delete"], CancellationToken.None);
        deletion.ExitCode.ShouldNotBe(0);
        ImmichSourceFiles.Snapshot(f.Source).ShouldBe(before);
    }

    [Fact]
    public async Task A_repeated_import_uploads_nothing_new()
    {
        using var f = new ImmichFixture();
        ImmichImportFiles.Seed(f);
        ImmichImportFiles.Camera(f);
        (await ImmichImportFiles.Import(f, execute: true)).ExitCode.ShouldBe(0);
        var uploads = f.Server.Uploads.Count;
        var again = await ImmichImportFiles.Import(f, execute: true);
        again.ExitCode.ShouldBe(0, again.Output);
        again.Output.ShouldContain("0 to upload, 3 already on the server", StringComparison.Ordinal);
        again.Output.ShouldContain("Imported: 3 -> 3 assets (+0); 0 created.", StringComparison.Ordinal);
        f.Server.Uploads.Count.ShouldBe(uploads);
    }

    [Fact]
    public async Task A_resumed_import_uploads_only_what_the_server_does_not_hold_and_identical_bytes_go_up_once()
    {
        using var f = new ImmichFixture();
        ImmichImportFiles.Seed(f);
        var media = ImmichImportFiles.Camera(f);
        ImmichSourceFiles.Write(f.Source, "copy/IMG_0001-copy.JPG", media["DCIM/100/IMG_0001.JPG"]);
        f.Server.Assets[ImmichSourceFiles.ChecksumOf("synthetic-photo-two")] = false;
        var result = await ImmichImportFiles.Import(f, execute: true);
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("2 to upload, 1 already on the server", StringComparison.Ordinal);
        f.Server.Uploads.Count.ShouldBe(2);
        f.Server.Assets.Count.ShouldBe(3);
    }

    [Fact]
    public async Task A_file_held_only_in_the_server_trash_fails_the_import_and_is_named()
    {
        using var f = new ImmichFixture();
        ImmichImportFiles.Seed(f);
        ImmichImportFiles.Camera(f);
        f.Server.Assets[ImmichSourceFiles.ChecksumOf("synthetic-photo-one")] = true;
        var rehearsal = await ImmichImportFiles.Import(f, execute: false);
        rehearsal.ExitCode.ShouldBe(1);
        rehearsal.Output.ShouldContain("1 only in its trash", StringComparison.Ordinal);
        var result = await ImmichImportFiles.Import(f, execute: true);
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("Not proven on the server: DCIM/100/IMG_0001.JPG", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_upload_that_adds_nothing_is_a_failure_whatever_the_uploader_says()
    {
        using var f = new ImmichFixture();
        ImmichImportFiles.Seed(f);
        ImmichImportFiles.Camera(f);
        f.Server.IgnoreUploads = true;
        var result = await ImmichImportFiles.Import(f, execute: true);
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("The server holds no more assets than before the upload", StringComparison.Ordinal);
        result.Output.ShouldContain("Not proven on the server:", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_file_over_the_declared_limit_refuses_the_whole_run_before_anything_is_uploaded()
    {
        using var f = new ImmichFixture();
        ImmichImportFiles.Seed(f);
        ImmichImportFiles.Camera(f);
        await File.WriteAllBytesAsync(Path.Join(f.Source, "DCIM", "huge.jpg"), new byte[1_048_577], TestContext.Current.CancellationToken);
        var result = await ImmichImportFiles.Import(f, execute: true, declaration: ImmichDeclarations.Replace("deviceId: test-device", "deviceId: test-device\n  maxFileMiB: 1"));
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("Refusing: 1 file(s) exceed the declared size limit, for example DCIM/huge.jpg. Nothing was uploaded.", StringComparison.Ordinal);
        f.Server.Uploads.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_missing_source_a_missing_password_or_a_wrong_credential_stops_before_anything_is_uploaded()
    {
        using var f = new ImmichFixture();
        ImmichImportFiles.Camera(f);
        var missing = await f.RunWith(ImmichFixture.Declaration, ["photos", "import", "--site", "{site}", "--source", Path.Join(f.Root, "absent"), "--execute"], CancellationToken.None);
        missing.Output.ShouldContain("No such source folder.", StringComparison.Ordinal);
        f.Server.Requests.ShouldBeEmpty();
        f.SecretReads.ShouldBe(0);
        var uninitialized = await ImmichImportFiles.Import(f, execute: true);
        uninitialized.ExitCode.ShouldBe(1);
        uninitialized.Output.ShouldContain("Immich has no administrator or refused the declared credential", StringComparison.Ordinal);
        ImmichImportFiles.Seed(f);
        f.Environment["IMMICH_PASSWORD_REF"] = "wrong-password";
        (await ImmichImportFiles.Import(f, execute: true)).ExitCode.ShouldBe(1);
        f.Environment.Remove("IMMICH_PASSWORD_REF");
        var requests = f.Server.Requests.Count;
        (await ImmichImportFiles.Import(f, execute: true)).Output.ShouldContain("password named by the declaration is missing", StringComparison.Ordinal);
        f.Server.Requests.Count.ShouldBe(requests);
        f.Server.Uploads.ShouldBeEmpty();
        f.Server.Requests.Select(static r => r.Path).ShouldNotContain("auth/admin-sign-up");
    }

    [Fact]
    public async Task A_refused_upload_fails_the_run_and_still_ends_the_session()
    {
        using var f = new ImmichFixture();
        ImmichImportFiles.Seed(f);
        ImmichImportFiles.Camera(f);
        f.Server.Fail("POST", "assets", HttpStatusCode.InternalServerError);
        var before = ImmichSourceFiles.Snapshot(f.Source);
        var result = await ImmichImportFiles.Import(f, execute: true);
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("Immich did not confirm the declared state (HTTP 500)", StringComparison.Ordinal);
        f.Server.Logouts.ShouldBe(f.Server.Logins);
        ImmichSourceFiles.Snapshot(f.Source).ShouldBe(before);
    }

    [Fact]
    public async Task An_interrupted_import_ends_its_session_is_resumable_and_the_next_run_finishes_the_job()
    {
        using var f = new ImmichFixture();
        ImmichImportFiles.Seed(f);
        ImmichImportFiles.Camera(f);
        f.Server.AfterUpload = count => f.Stop.Cancel();
        var interrupted = await ImmichImportFiles.Import(f, execute: true);
        interrupted.ExitCode.ShouldBe(130);
        interrupted.Output.ShouldContain("Stopped. The import is resumable", StringComparison.Ordinal);
        f.Server.Logouts.ShouldBe(f.Server.Logins);
        f.Server.Assets.Count.ShouldBe(1);
        f.Server.AfterUpload = null;
        f.ResetStop();
        var resumed = await ImmichImportFiles.Import(f, execute: true);
        resumed.ExitCode.ShouldBe(0, resumed.Output);
        f.Server.Assets.Count.ShouldBe(3);
    }

    [Theory]
    [InlineData(0L, 1, 120)]
    [InlineData(1_048_576L, 1, 121)]
    [InlineData(4_294_967_296L, 1, 4216)]
    [InlineData(4_294_967_296L, 8, 632)]
    public void An_upload_may_take_the_setup_allowance_plus_the_time_the_file_needs_at_the_slowest_accepted_rate(long length, int rate, int seconds)
        => ImmichUploader.Deadline(length, rate).ShouldBe(TimeSpan.FromSeconds(seconds));

    [Fact]
    public async Task A_minimal_photos_section_uses_the_neutral_device_and_ignores_no_directory()
    {
        using var f = new ImmichFixture();
        ImmichImportFiles.Seed(f);
        ImmichImportFiles.Camera(f);
        var declaration = ImmichFixture.Declaration[..ImmichFixture.Declaration.IndexOf("photos:", StringComparison.Ordinal)] + "photos:\n  apiKeyRef: IMMICH_KEY_REF\n";
        var result = await ImmichImportFiles.Import(f, execute: true, declaration);
        result.ExitCode.ShouldBe(0, result.Output);
        f.Server.Uploads.All(static upload => upload.Fields["deviceId"] == "sharedkernel-inventory").ShouldBeTrue();
        f.Server.Uploads.Count.ShouldBe(4);
    }

    [Fact]
    public async Task A_declaration_without_the_needed_sections_is_refused()
    {
        using var f = new ImmichFixture();
        ImmichImportFiles.Camera(f);
        var result = await ImmichImportFiles.Import(f, execute: false, declaration: ImmichDeclarations.WithoutPhotos);
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("needs both an admin and a photos section.", StringComparison.Ordinal);
        f.Server.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("server/media-types", "[]")]
    [InlineData("server/media-types", "{\"image\":[\".jpg\"]}")]
    [InlineData("server/media-types", "{\"image\":[1],\"video\":[],\"sidecar\":[]}")]
    [InlineData("server/media-types", "{\"image\":[null],\"video\":[],\"sidecar\":[]}")]
    [InlineData("assets/statistics", "{}")]
    public async Task A_response_in_the_wrong_shape_stops_the_import_before_anything_is_uploaded(string path, string body)
    {
        using var f = new ImmichFixture();
        ImmichImportFiles.Seed(f);
        ImmichImportFiles.Camera(f);
        f.Server.Replace(path, body);
        var result = await ImmichImportFiles.Import(f, execute: true);
        result.ExitCode.ShouldBe(1);
        f.Server.Uploads.ShouldBeEmpty();
        f.Server.Logouts.ShouldBe(f.Server.Logins);
    }

    [Fact(SkipUnless = nameof(Unix), Skip = "Creating a symbolic link needs a privilege on Windows.")]
    public async Task A_link_is_never_followed_out_of_the_source_tree()
    {
        using var f = new ImmichFixture();
        ImmichImportFiles.Seed(f);
        ImmichImportFiles.Camera(f);
        var outside = Path.Join(f.Root, "outside");
        ImmichSourceFiles.Write(outside, "private.jpg", "outside-the-source");
        Directory.CreateSymbolicLink(Path.Join(f.Source, "linked"), outside);
        File.CreateSymbolicLink(Path.Join(f.Source, "link.jpg"), Path.Join(outside, "private.jpg"));
        var result = await ImmichImportFiles.Import(f, execute: true);
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("2 link(s) left alone", StringComparison.Ordinal);
        f.Server.Assets.ContainsKey(ImmichSourceFiles.ChecksumOf("outside-the-source")).ShouldBeFalse();
    }

    /// <summary>Gets whether the platform can create symbolic links without a privilege.</summary>
    public static bool Unix => !OperatingSystem.IsWindows();
}
