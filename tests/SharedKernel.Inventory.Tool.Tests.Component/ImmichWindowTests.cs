namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that a photograph is verified only when every media file of it is proven on the server, and that every doubt fails closed.</summary>
public sealed class ImmichWindowTests
{
    [Fact]
    public async Task A_photo_whose_every_file_is_on_the_server_is_verified_in_one_request_and_the_sources_are_untouched()
    {
        // Arrange
        using var f = new ImmichFixture();
        var still = ImmichWindowFiles.Uploaded(f, "a.jpg", "still-a");
        var live = ImmichWindowFiles.Uploaded(f, "a.mov", "motion-a");
        var report = ImmichWindowFiles.Report(f.Root, "run-1.json", ImmichWindowFiles.Record(still, "id-a"), ImmichWindowFiles.Record(live, "id-a"), ImmichWindowFiles.Record(still + ".xmp", "id-a", sidecar: true));
        var candidates = ImmichWindowFiles.Candidates(f.Root, "id-a");
        var before = ImmichSourceFiles.Snapshot(f.Source);
        var output = Path.Join(f.Root, "verified.txt");

        // Act
        var result = await ImmichWindowFiles.Verify(f, candidates, [report], output);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("1 of 1 candidate(s) verified; the output file now lists 1", StringComparison.Ordinal);
        var listing = await File.ReadAllTextAsync(output, TestContext.Current.CancellationToken);
        var listed = listing.ReplaceLineEndings("\n");
        listed.ShouldBe("id-a\n");
        var check = f.Server.Requests.Where(static r => r.Path == "assets/bulk-upload-check").ShouldHaveSingleItem();
        check.Key.ShouldBe(FakeImmich.ApiKey);
        check.Bearer.ShouldBeNull();
        f.Server.Writes.ShouldBeEmpty();
        ImmichSourceFiles.Snapshot(f.Source).ShouldBe(before);
    }

    [Fact]
    public async Task A_file_the_server_lacks_keeps_the_photo_out_while_another_photo_still_verifies()
    {
        // Arrange
        using var f = new ImmichFixture();
        var kept = ImmichWindowFiles.Uploaded(f, "a.jpg", "still-a");
        var half = ImmichSourceFiles.Write(f.Source, "a.mov", "motion-never-uploaded");
        var other = ImmichWindowFiles.Uploaded(f, "b.jpg", "still-b");
        var report = ImmichWindowFiles.Report(f.Root, "run-1.json", ImmichWindowFiles.Record(kept, "id-a"), ImmichWindowFiles.Record(half, "id-a"), ImmichWindowFiles.Record(other, "id-b"));
        var output = Path.Join(f.Root, "verified.txt");

        // Act
        var result = await ImmichWindowFiles.Verify(f, ImmichWindowFiles.Candidates(f.Root, "id-a", "id-b"), [report], output);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("id-a: ", StringComparison.Ordinal);
        result.Output.ShouldContain(": not on the server", StringComparison.Ordinal);
        result.Output.ShouldContain("1 of 2 candidate(s) verified", StringComparison.Ordinal);
        var listing = await File.ReadAllTextAsync(output, TestContext.Current.CancellationToken);
        var listed = listing.ReplaceLineEndings("\n");
        listed.ShouldBe("id-b\n");
    }

    [Fact]
    public async Task A_copy_only_in_the_server_trash_is_not_a_copy()
    {
        // Arrange
        using var f = new ImmichFixture();
        var path = ImmichWindowFiles.Uploaded(f, "a.jpg", "still-a");
        f.Server.Assets[ImmichSourceFiles.Checksum(path)] = true;
        var output = Path.Join(f.Root, "verified.txt");

        // Act
        var result = await ImmichWindowFiles.Verify(f, ImmichWindowFiles.Candidates(f.Root, "id-a"), [ImmichWindowFiles.Report(f.Root, "run-1.json", ImmichWindowFiles.Record(path, "id-a"))], output);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("only in the server's trash", StringComparison.Ordinal);
        File.Exists(output).ShouldBeFalse();
    }

    [Theory]
    [InlineData("error", "could not convert")]
    [InlineData("missing", "")]
    public async Task An_export_error_or_a_missing_file_keeps_the_photo(string kind, string message)
    {
        // Arrange
        using var f = new ImmichFixture();
        var good = ImmichWindowFiles.Uploaded(f, "a.jpg", "still-a");
        var failed = kind == "error"
            ? ImmichWindowFiles.Record(Path.Join(f.Source, "a-edit.jpg"), "id-a", error: message)
            : ImmichWindowFiles.Record(Path.Join(f.Source, "a-edit.jpg"), "id-a", missing: true);

        // Act
        var result = await ImmichWindowFiles.Verify(f, ImmichWindowFiles.Candidates(f.Root, "id-a"), [ImmichWindowFiles.Report(f.Root, "run-1.json", ImmichWindowFiles.Record(good, "id-a"), failed)], Path.Join(f.Root, "v.txt"));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("id-a: ", StringComparison.Ordinal);
        result.Output.ShouldContain("0 of 1 candidate(s) verified; the output file was left as it was.", StringComparison.Ordinal);
        f.Server.Requests.Select(static request => request.Path).ShouldBe(["users/me"], "a photo with a known gap needs no request beyond the check of the key's owner");
    }

    [Fact]
    public async Task A_later_report_supersedes_an_earlier_failure_of_the_same_file()
    {
        // Arrange
        using var f = new ImmichFixture();
        var path = ImmichWindowFiles.Uploaded(f, "a.jpg", "still-a");
        var first = ImmichWindowFiles.Report(f.Root, "run-1.json", ImmichWindowFiles.Record(path, "id-a", error: "disk full"));
        var second = ImmichWindowFiles.Report(f.Root, "run-2.json", ImmichWindowFiles.Record(path, "id-a"));

        // Act
        var result = await ImmichWindowFiles.Verify(f, ImmichWindowFiles.Candidates(f.Root, "id-a"), [second, first], Path.Join(f.Root, "v.txt"));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        var older = await ImmichWindowFiles.Verify(f, ImmichWindowFiles.Candidates(f.Root, "id-a"), [first], Path.Join(f.Root, "w.txt"));
        older.ShouldNotLeakSecrets();
        older.ExitCode.ShouldBe(1);
    }

    [Fact]
    public async Task A_candidate_that_was_never_exported_is_named_and_the_rest_still_verify()
    {
        // Arrange
        using var f = new ImmichFixture();
        var path = ImmichWindowFiles.Uploaded(f, "a.jpg", "still-a");

        // Act
        var result = await ImmichWindowFiles.Verify(f, ImmichWindowFiles.Candidates(f.Root, "id-a", "id-ghost"), [ImmichWindowFiles.Report(f.Root, "run-1.json", ImmichWindowFiles.Record(path, "id-a"))], Path.Join(f.Root, "v.txt"));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("id-ghost: in no report; never exported", StringComparison.Ordinal);
        var listing = await File.ReadAllTextAsync(Path.Join(f.Root, "v.txt"), TestContext.Current.CancellationToken);
        var listed = listing.ReplaceLineEndings("\n");
        listed.ShouldBe("id-a\n");
    }

    [Fact]
    public async Task Rows_of_photos_that_are_not_candidates_are_never_hashed_or_asked_about()
    {
        // Arrange
        using var f = new ImmichFixture();
        var wanted = ImmichWindowFiles.Uploaded(f, "a.jpg", "still-a");
        var excluded = ImmichSourceFiles.Write(f.Source, "excluded-photo.jpg", "shared-library-photo");
        var report = ImmichWindowFiles.Report(f.Root, "run-1.json", ImmichWindowFiles.Record(wanted, "id-a"), ImmichWindowFiles.Record(excluded, "id-shared"));

        // Act
        var result = await ImmichWindowFiles.Verify(f, ImmichWindowFiles.Candidates(f.Root, "id-a"), [report], Path.Join(f.Root, "v.txt"));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        f.Server.Requests.Where(static r => r.Path == "assets/bulk-upload-check").ShouldHaveSingleItem().Body.ShouldNotContain("excluded-photo", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_error_that_no_photo_owns_verifies_nothing_at_all()
    {
        // Arrange
        using var f = new ImmichFixture();
        var path = ImmichWindowFiles.Uploaded(f, "a.jpg", "still-a");
        var report = ImmichWindowFiles.Report(f.Root, "run-1.json", ImmichWindowFiles.Record(path, "id-a"), ImmichWindowFiles.Record(Path.Join(f.Source, "orphan.jpg"), null, error: "boom"));

        // Act
        var result = await ImmichWindowFiles.Verify(f, ImmichWindowFiles.Candidates(f.Root, "id-a"), [report], Path.Join(f.Root, "v.txt"));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("failed, no photo attached:", StringComparison.Ordinal);
        result.Output.ShouldContain("A failure nobody owns could belong to any photo here; nothing verified.", StringComparison.Ordinal);
        f.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_photo_with_only_sidecars_and_a_file_gone_from_staging_are_not_proof()
    {
        // Arrange
        using var f = new ImmichFixture();
        var sidecar = ImmichSourceFiles.Write(f.Source, "a.xmp", "metadata");
        var gone = ImmichWindowFiles.Uploaded(f, "b.jpg", "still-b");
        var report = ImmichWindowFiles.Report(f.Root, "run-1.json", ImmichWindowFiles.Record(sidecar, "id-a", sidecar: true), ImmichWindowFiles.Record(gone, "id-b"));
        File.Delete(gone);

        // Act
        var result = await ImmichWindowFiles.Verify(f, ImmichWindowFiles.Candidates(f.Root, "id-a", "id-b"), [report], Path.Join(f.Root, "v.txt"));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("id-a: no media file exported, only sidecars", StringComparison.Ordinal);
        result.Output.ShouldContain("gone from staging, nothing to hash", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Verified_identifiers_accumulate_across_runs_and_the_output_is_never_written_empty()
    {
        // Arrange
        using var f = new ImmichFixture();
        var one = ImmichWindowFiles.Uploaded(f, "a.jpg", "still-a");
        var two = ImmichWindowFiles.Uploaded(f, "b.jpg", "still-b");
        var output = Path.Join(f.Root, "v.txt");

        // Act
        await File.WriteAllTextAsync(output, "id-old\nid-b\n", TestContext.Current.CancellationToken);

        // Assert
        var verification = await ImmichWindowFiles.Verify(f, ImmichWindowFiles.Candidates(f.Root, "id-a"), [ImmichWindowFiles.Report(f.Root, "r1.json", ImmichWindowFiles.Record(one, "id-a"))], output);
        verification.ShouldNotLeakSecrets();
        verification.ExitCode.ShouldBe(0);
        var verifiedListing = await File.ReadAllTextAsync(output, TestContext.Current.CancellationToken);
        var listed = verifiedListing.ReplaceLineEndings("\n");
        listed.ShouldBe("id-a\nid-b\nid-old\n");
        File.Delete(one);
        File.Delete(two);
        var empty = await ImmichWindowFiles.Verify(f, ImmichWindowFiles.Candidates(f.Root, "id-a"), [ImmichWindowFiles.Report(f.Root, "r1.json", ImmichWindowFiles.Record(one, "id-a"))], output);
        empty.ShouldNotLeakSecrets();
        empty.ExitCode.ShouldBe(1);
        var reverifiedListing = await File.ReadAllTextAsync(output, TestContext.Current.CancellationToken);
        listed = reverifiedListing.ReplaceLineEndings("\n");
        listed.ShouldBe("id-a\nid-b\nid-old\n");
        File.Exists(output + ".tmp").ShouldBeFalse();
    }

    [Fact]
    public async Task A_large_window_is_asked_about_in_batches_and_a_file_over_the_limit_is_a_gap()
    {
        // Arrange
        using var f = new ImmichFixture();
        var records = Enumerable.Range(0, 1100).Select(index => ImmichWindowFiles.Record(ImmichWindowFiles.Uploaded(f, $"p{index}.jpg", $"photo-{index}"), $"id-{index:D4}")).ToArray();
        var big = Path.Join(f.Source, "big.jpg");
        await File.WriteAllBytesAsync(big, new byte[1_048_577], TestContext.Current.CancellationToken);
        var report = ImmichWindowFiles.Report(f.Root, "run-1.json", [.. records, ImmichWindowFiles.Record(big, "id-big")]);
        var ids = records.Select(static record => record["uuid"]!.GetValue<string>()).Append("id-big").ToArray();

        // Act
        var result = await ImmichWindowFiles.Verify(f, ImmichWindowFiles.Candidates(f.Root, ids), [report], Path.Join(f.Root, "v.txt"), ImmichDeclarations.Replace("deviceId: test-device", "deviceId: test-device\n  maxFileMiB: 1"));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("id-big: ", StringComparison.Ordinal);
        result.Output.ShouldContain("larger than the declared limit", StringComparison.Ordinal);
        f.Server.Requests.Count(static r => r.Path == "assets/bulk-upload-check").ShouldBe(3);
        result.Output.ShouldContain("1100 of 1101 candidate(s) verified", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{}", "Immich did not confirm the declared state", 2)]
    [InlineData("{\"results\":[]}", ": not on the server", 1)]
    [InlineData("{\"results\":[{\"id\":\"unrelated\",\"action\":\"reject\",\"reason\":\"duplicate\"}]}", ": not on the server", 1)]
    public async Task An_answer_that_omits_a_file_or_lacks_results_is_never_proof(string answer, string expected, int exitCode)
    {
        // Arrange
        using var f = new ImmichFixture();
        var photo = ImmichPhoto.Uploaded(f);
        f.Server.BulkCheckAnswer = answer;

        // Act
        var result = await photo.Verify(f);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(exitCode);
        result.Output.ShouldContain(expected, StringComparison.Ordinal);
        File.Exists(Path.Join(f.Root, "v.txt")).ShouldBeFalse();
    }

    [Fact]
    public async Task The_window_report_member_names_are_declared_by_the_site()
    {
        // Arrange
        using var f = new ImmichFixture();
        var path = ImmichWindowFiles.Uploaded(f, "a.jpg", "still-a");
        var report = Path.Join(f.Root, "r.json");
        await File.WriteAllTextAsync(report, $$"""[{"path":{{System.Text.Json.JsonSerializer.Serialize(path)}},"photo":"id-a","problem":"","sidecar":false}]""", TestContext.Current.CancellationToken);
        var declaration = ImmichDeclarations.Replace("deviceId: test-device", "deviceId: test-device\n  window:\n    fileField: path\n    identifierField: photo\n    failureFields:\n      - problem\n    sidecarFlags:\n      - sidecar");

        // Act
        var result = await ImmichWindowFiles.Verify(f, ImmichWindowFiles.Candidates(f.Root, "id-a"), [report], Path.Join(f.Root, "v.txt"), declaration);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
    }

    [Fact]
    public async Task Without_a_key_an_empty_candidate_list_or_a_missing_report_the_command_stops_before_asking_the_server()
    {
        // Arrange
        using var f = new ImmichFixture();
        var path = ImmichWindowFiles.Uploaded(f, "a.jpg", "still-a");
        var report = ImmichWindowFiles.Report(f.Root, "r.json", ImmichWindowFiles.Record(path, "id-a"));
        var candidates = ImmichWindowFiles.Candidates(f.Root, "id-a");
        var output = Path.Join(f.Root, "v.txt");
        f.Environment.Remove("IMMICH_KEY_REF");

        // Act, Assert
        var missingKey = await ImmichWindowFiles.Verify(f, candidates, [report], output);
        missingKey.ShouldNotLeakSecrets();
        missingKey.Output.ShouldContain("The API key named by the declaration is missing", StringComparison.Ordinal);
        f.Environment["IMMICH_KEY_REF"] = FakeImmich.ApiKey;
        var missingReport = await ImmichWindowFiles.Verify(f, candidates, [report, Path.Join(f.Root, "absent.json")], output);
        missingReport.ShouldNotLeakSecrets();
        missingReport.Output.ShouldContain("No such report:", StringComparison.Ordinal);
        var noIdentifiers = await ImmichWindowFiles.Verify(f, ImmichWindowFiles.Candidates(f.Root), [report], output);
        noIdentifiers.ShouldNotLeakSecrets();
        noIdentifiers.Output.ShouldContain("lists no identifiers", StringComparison.Ordinal);
        var unconfigured = await f.RunWith(ImmichDeclarations.Replace("  apiKeyRef: IMMICH_KEY_REF\n  email: photos@example.test\n", string.Empty), ["photos", "verify-window", "--site", "{site}", "--candidates", candidates, "--reports", report, "--out", output], CancellationToken.None);
        unconfigured.ShouldNotLeakSecrets();
        unconfigured.Output.ShouldContain("has no photos.apiKeyRef.", StringComparison.Ordinal);
        f.Server.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("[1]")]
    [InlineData("[{\"uuid\":\"id-a\"}]")]
    public async Task A_report_that_is_not_a_list_of_records_with_files_fails_closed(string content)
    {
        // Arrange
        using var f = new ImmichFixture();
        var report = Path.Join(f.Root, "r.json");
        await File.WriteAllTextAsync(report, content, TestContext.Current.CancellationToken);

        // Act
        var result = await ImmichWindowFiles.Verify(f, ImmichWindowFiles.Candidates(f.Root, "id-a"), [report], Path.Join(f.Root, "v.txt"));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldBeUnconfirmedByImmich();
        f.Server.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("[{\"filename\":\"X\",\"uuid\":\"id-a\",\"error\":[\"e\"]}]")]
    [InlineData("[{\"filename\":\"X\",\"uuid\":\"id-a\",\"error\":{\"a\":1}}]")]
    [InlineData("[{\"filename\":\"X\",\"uuid\":\"id-a\",\"error\":3}]")]
    [InlineData("[{\"filename\":\"X\",\"uuid\":\"id-a\",\"error\":1.5}]")]
    [InlineData("[{\"filename\":\"X\",\"uuid\":\"id-a\",\"error\":true}]")]
    public async Task Any_non_empty_failure_marker_keeps_the_photo(string content)
    {
        // Arrange
        using var f = new ImmichFixture();
        var report = Path.Join(f.Root, "r.json");
        await File.WriteAllTextAsync(report, content, TestContext.Current.CancellationToken);

        // Act
        var result = await ImmichWindowFiles.Verify(f, ImmichWindowFiles.Candidates(f.Root, "id-a"), [report], Path.Join(f.Root, "v.txt"));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("0 of 1 candidate(s) verified", StringComparison.Ordinal);
    }
}
