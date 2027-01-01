using System.Formats.Tar;

namespace SharedKernel.CI.Tool.Tests;

/// <summary>
/// Tests <c>pack-image-inputs</c> and <c>fetch-image-inputs</c>, which move the inputs of a job image between a directory
/// and one archive at a pinned address.
/// </summary>
[TestScope(TestScope.Component)]
public sealed class ImageInputsCommandTests
{
    [Fact]
    public async Task Packing_the_same_inputs_twice_gives_the_same_bytes_in_path_order()
    {
        // Arrange
        using var inputs = new ImageInputsScenario();
        var first = await inputs.Pack();
        var firstBytes = await File.ReadAllBytesAsync(inputs.Archive, TestContext.Current.CancellationToken);

        // WHY: Neither a file time nor a file that the list does not name reaches the archive.
        File.SetLastWriteTimeUtc(Path.Combine(inputs.Inputs, ImageInputsScenario.Tool), new DateTime(2020, 5, 17, 0, 0, 0, DateTimeKind.Utc));
        await File.WriteAllTextAsync(Path.Combine(inputs.Inputs, "unlisted.txt"), "not an input", TestContext.Current.CancellationToken);

        // Act
        var second = await inputs.Pack();

        // Assert
        first.ShouldSucceed();
        second.ShouldSucceed();
        var bytes = await File.ReadAllBytesAsync(inputs.Archive, TestContext.Current.CancellationToken);
        bytes.ShouldBe(firstBytes, "The same inputs give the same archive, byte for byte.");
        second.Output.ShouldBe($"Wrote {inputs.Archive}: 2 files, {bytes.Length} bytes, SHA-256 {ImageInputsScenario.Hash(bytes)}.\n");
        var entries = CandidateTarEntries.Read(bytes);
        string[] entryNames = [.. entries.Select(static entry => entry.Name)];
        entryNames.ShouldBe([ImageInputsScenario.Tool, ImageInputsScenario.Package]);
        foreach (var entry in entries)
        {
            entry.Content.ShouldBe(inputs.Files[entry.Name]);
            entry.Type.ShouldBe(TarEntryType.RegularFile);
            entry.Mode.ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
            entry.Uid.ShouldBe(0);
            entry.ModificationTime.ShouldBe(new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero));
        }
    }

    [Theory]
    [InlineData(false, ImageInputsScenario.Package + " does not match its SHA-256 in SHA256SUMS.")]
    [InlineData(true, ImageInputsScenario.Package + " is not in the inputs directory.")]
    public async Task Packing_fails_for_an_input_that_is_changed_or_missing_and_writes_no_archive(bool missing, string expectedError)
    {
        // Arrange
        using var inputs = new ImageInputsScenario();
        var file = Path.Combine(inputs.Inputs, ImageInputsScenario.Package);
        if (missing)
        {
            File.Delete(file);
        }
        else
        {
            await File.WriteAllTextAsync(file, "another package", TestContext.Current.CancellationToken);
        }

        // Act
        var run = await inputs.Pack();

        // Assert
        run.ShouldFail(2, expectedError);
        Directory.GetFiles(inputs.Base).ShouldBeEmpty("Neither the archive nor a partial one is left.");
    }

    [Fact]
    public async Task A_packed_archive_is_fetched_into_exactly_the_listed_files_without_credentials()
    {
        // Arrange
        using var inputs = new ImageInputsScenario();
        var pack = await inputs.Pack();
        var archive = await File.ReadAllBytesAsync(inputs.Archive, TestContext.Current.CancellationToken);

        // Act
        var run = await inputs.Fetch(archive);

        // Assert
        pack.ShouldSucceed();
        run.ShouldSucceed();
        run.Output.ShouldBe($"Fetched 2 files into {inputs.Output}.\n");
        var fetched = inputs.Fetched();
        string[] names = [.. fetched.Keys.Order(StringComparer.Ordinal)];
        names.ShouldBe([ImageInputsScenario.Tool, ImageInputsScenario.Package]);
        fetched[ImageInputsScenario.Tool].ShouldBe(inputs.Files[ImageInputsScenario.Tool]);
        fetched[ImageInputsScenario.Package].ShouldBe(inputs.Files[ImageInputsScenario.Package]);
        var request = inputs.Server.Requests.ShouldHaveSingleItem();
        request.Uri.AbsoluteUri.ShouldBe(ImageInputsScenario.Address);
        request.HasAuthorization.ShouldBeFalse();
        string?[] directories = [.. Directory.GetDirectories(inputs.Base).Select(Path.GetFileName).Order(StringComparer.Ordinal)];
        directories.ShouldBe(["fetched", "inputs", "recipe"], "No scratch directory is left beside the output.");
    }

    [Fact]
    public async Task An_archive_with_another_hash_is_refused_before_anything_is_unpacked()
    {
        // Arrange
        using var inputs = new ImageInputsScenario();

        // Act
        var run = await inputs.Fetch(inputs.ListedArchive(), new string('0', 64));

        // Assert
        run.ShouldFail(2, $"The archive at {ImageInputsScenario.Address} does not match the given SHA-256.");
        inputs.Fetched().ShouldBeEmpty();
    }

    [Fact]
    public async Task An_archive_with_a_file_that_the_list_does_not_name_is_refused()
    {
        // Arrange
        using var inputs = new ImageInputsScenario();
        var archive = ImageInputsScenario.Tar(
            (ImageInputsScenario.Package, inputs.Files[ImageInputsScenario.Package]),
            (ImageInputsScenario.Tool, inputs.Files[ImageInputsScenario.Tool]),
            ("../escape.sh", [1]));

        // Act
        var run = await inputs.Fetch(archive);

        // Assert
        run.ShouldFail(2, "The archive holds ../escape.sh, which is not a regular file that SHA256SUMS lists once.");
        inputs.Fetched().ShouldBeEmpty();
        File.Exists(Path.Combine(inputs.Base, "escape.sh")).ShouldBeFalse();
    }

    [Fact]
    public async Task An_archive_that_names_an_input_twice_is_refused()
    {
        // Arrange
        using var inputs = new ImageInputsScenario();
        var archive = ImageInputsScenario.Tar(
            (ImageInputsScenario.Tool, inputs.Files[ImageInputsScenario.Tool]),
            (ImageInputsScenario.Tool, inputs.Files[ImageInputsScenario.Tool]));

        // Act
        var run = await inputs.Fetch(archive);

        // Assert
        run.ShouldFail(2, $"The archive holds {ImageInputsScenario.Tool}, which is not a regular file that SHA256SUMS lists once.");
        inputs.Fetched().ShouldBeEmpty();
    }

    [Fact]
    public async Task An_archive_without_a_listed_file_is_refused()
    {
        // Arrange
        using var inputs = new ImageInputsScenario();
        var archive = ImageInputsScenario.Tar((ImageInputsScenario.Tool, inputs.Files[ImageInputsScenario.Tool]));

        // Act
        var run = await inputs.Fetch(archive);

        // Assert
        run.ShouldFail(2, $"The archive lacks {ImageInputsScenario.Package}, which SHA256SUMS lists.");
        inputs.Fetched().ShouldBeEmpty();
    }

    [Fact]
    public async Task An_archive_with_a_changed_file_is_refused()
    {
        // Arrange
        using var inputs = new ImageInputsScenario();
        var archive = ImageInputsScenario.Tar(
            (ImageInputsScenario.Package, [.. inputs.Files[ImageInputsScenario.Package], 0]),
            (ImageInputsScenario.Tool, inputs.Files[ImageInputsScenario.Tool]));

        // Act
        var run = await inputs.Fetch(archive);

        // Assert
        run.ShouldFail(2, $"{ImageInputsScenario.Package} in the archive does not match its SHA-256 in SHA256SUMS.");
        inputs.Fetched().ShouldBeEmpty();
    }

    [Fact]
    public async Task An_existing_output_directory_is_not_replaced()
    {
        // Arrange
        using var inputs = new ImageInputsScenario();
        Directory.CreateDirectory(inputs.Output);
        await File.WriteAllTextAsync(Path.Combine(inputs.Output, "kept.txt"), "kept", TestContext.Current.CancellationToken);

        // Act
        var run = await inputs.Fetch(inputs.ListedArchive());

        // Assert
        run.ShouldFail(2, $"The output directory already exists: {inputs.Output}.");
        string[] kept = [.. inputs.Fetched().Keys];
        kept.ShouldBe(["kept.txt"]);
        inputs.Server.Requests.ShouldBeEmpty("Nothing is downloaded for an output that cannot be written.");
    }

    [Fact]
    public async Task An_archive_larger_than_the_limit_is_refused()
    {
        // Arrange
        using var inputs = new ImageInputsScenario();
        var archive = ImageInputsScenario.Tar((ImageInputsScenario.Tool, new byte[2 * 1024 * 1024]));

        // Act
        var run = await inputs.Fetch(archive, ImageInputsScenario.Hash(archive), "--max-mib", "1");

        // Assert
        run.ShouldFail(2, $"GET {ImageInputsScenario.Address} exceeds the archive limit of 1 MiB.");
        inputs.Fetched().ShouldBeEmpty();
    }

    [Theory]
    [InlineData("http://packages.example.test/inputs.tar")]
    [InlineData("https://user:secret@packages.example.test/inputs.tar")]
    [InlineData("inputs.tar")]
    public async Task An_address_that_is_not_plain_https_is_a_command_line_error(string address)
    {
        // Arrange
        using var inputs = new ImageInputsScenario();

        // Act
        var run = await inputs.Run(
            ["fetch-image-inputs", "--url", address, "--sha256", new string('0', 64), "--checksums", inputs.Checksums, "--output", "fetched"]);

        // Assert
        run.ExitCode.ShouldNotBe(0);
        run.Error.ShouldContain("--url requires an absolute HTTPS address without user information", StringComparison.Ordinal);
        inputs.Server.Requests.ShouldBeEmpty();
    }
}
