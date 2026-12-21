using System.Formats.Tar;
using System.Security.Cryptography;

namespace SharedKernel.IO.Tests.Unit;

/// <summary>Checks bounded stream verification, member policies and transport completeness.</summary>
public sealed class TarBundleTests
{
    [Fact]
    public async Task Compares_empty_and_nested_files_by_ordinal_path_and_independent_digest()
    {
        // Arrange
        var contents = new string('x', 74000);
        var packed = TarFixture.Gzip(new("./", Type: TarEntryType.Directory), new("././sub/", Type: TarEntryType.Directory), new("././sub/member", contents), new("empty", ""));
        var digest = Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(contents)));
        var expected = new Dictionary<string, string?> { ["empty"] = Convert.ToHexStringLower(SHA256.HashData([])), ["sub/member"] = digest };

        // Act
        var observed = await TarBundleFixture.Compare(packed, expected);

        // Assert
        observed.ShouldNotBeNull();
        observed.Keys.ToArray().ShouldBe(["empty", "sub/member"]);
        observed.Values.ToArray().ShouldBe([TarMemberVerdict.Match, TarMemberVerdict.Match]);
    }

    [Theory]
    [InlineData("gzip footer")]
    [InlineData("gzip crc")]
    [InlineData("trailing garbage")]
    [InlineData("trailing footer")]
    [InlineData("tar checksum")]
    [InlineData("invalid size")]
    [InlineData("partial header")]
    [InlineData("partial data")]
    [InlineData("no terminator")]
    [InlineData("one end block")]
    [InlineData("nonzero tail")]
    [InlineData("partial padding")]
    [InlineData("nonzero file padding")]
    public async Task Fails_closed_on_damaged_transport_even_if_the_manifest_already_differs(string defect)
    {
        // Arrange
        var bytes = TarBundleFixture.Damaged(defect);

        // Act
        Func<Task> compare = async () => await TarBundleFixture.Compare(bytes);

        // Assert
        await compare.ShouldThrow<InvalidDataException>();
    }

    [Theory]
    [InlineData(TarEntryType.HardLink)]
    [InlineData(TarEntryType.SymbolicLink)]
    [InlineData(TarEntryType.Fifo)]
    public async Task Refuses_non_file_members(TarEntryType type)
    {
        // Arrange
        var link = type is TarEntryType.HardLink or TarEntryType.SymbolicLink ? "ordinary" : null;
        var bytes = TarFixture.Gzip(new TarEntrySpec("member", Type: type, LinkName: link));

        // Act
        Func<Task> compare = async () => await TarBundleFixture.Compare(bytes);

        // Assert
        await compare.ShouldThrow<InvalidDataException>();
    }

    [Theory]
    [InlineData("../outside")]
    [InlineData("sub/../outside")]
    [InlineData("/absolute")]
    [InlineData("C:/absolute")]
    public async Task Refuses_unsafe_archive_and_manifest_names(string name)
    {
        // Arrange
        var unsafeArchive = TarFixture.Gzip(new TarEntrySpec(name, "x"));
        var safeArchive = TarFixture.Gzip(new TarEntrySpec("safe", "x"));
        Func<Task> member = async () => await TarBundleFixture.Compare(unsafeArchive);
        Func<Task> manifest = async () => await TarBundleFixture.Compare(safeArchive, new() { [name] = null });

        // Act, Assert
        await member.ShouldThrow<InvalidDataException>();
        await manifest.ShouldThrow<InvalidDataException>();
    }

    [Theory]
    [InlineData("folder/")]
    [InlineData("folder/child")]
    public async Task Refuses_a_file_used_as_a_directory_in_any_order(string name)
    {
        // Arrange
        var directory = name[^1] == '/';

        // Act
        var other = directory ? new TarEntrySpec(name, Type: TarEntryType.Directory) : new TarEntrySpec(name, "data");

        // Assert
        foreach (var entries in new[] { new[] { new TarEntrySpec("folder", "file"), other }, new[] { other, new TarEntrySpec("folder", "file") } })
        {
            Func<Task> compare = async () => await TarBundleFixture.Compare(TarFixture.Gzip(entries));
            await compare.ShouldThrow<InvalidDataException>();
        }
    }

    [Fact]
    public async Task Bounds_the_combined_logical_contents_of_sparse_files_even_when_their_tar_representation_is_small()
    {
        // Arrange
        var bytes = TarBundleFixture.SparsePair();
        var expected = new Dictionary<string, string?> { ["left"] = null, ["right"] = null };

        // Act
        var exact = await TarBundleFixture.Compare(bytes, expected, maxBytes: 131072);

        // Assert
        exact.ShouldNotBeNull().Values.ToArray().ShouldBe([TarMemberVerdict.Match, TarMemberVerdict.Match]);
        Func<Task> exceedsTotal = async () => await TarBundleFixture.Compare(bytes, expected, maxBytes: 100000);
        await exceedsTotal.ShouldThrow<InvalidDataException>();
    }

    [Theory]
    [InlineData("1", "1")]
    [InlineData("2", "0")]
    public async Task Refuses_sparse_format_versions_without_a_verified_logical_reader(string major, string minor)
    {
        // Arrange
        var bytes = TarBundleFixture.SparsePair(major, minor);

        // Act
        Func<Task> compare = async () => await TarBundleFixture.Compare(bytes);

        // Assert
        await compare.ShouldThrow<InvalidDataException>();
    }

    [Theory]
    [InlineData("path", "logical")]
    [InlineData("size", "16")]
    [InlineData("GNU.sparse.name", "sparse")]
    public async Task Refuses_global_fields_that_can_change_the_interpretation_of_a_physical_regular_member(string field, string value)
    {
        // Arrange
        var bytes = TarBundleFixture.GlobalEntry(field, value);

        // Act
        Func<Task> compare = async () => await TarBundleFixture.Compare(bytes, new() { ["stored"] = null });

        // Assert
        await compare.ShouldThrow<InvalidDataException>();
    }

    [Fact]
    public async Task Accepts_global_descriptive_metadata_that_does_not_change_members()
    {
        // Arrange
        var bytes = TarBundleFixture.GlobalEntry("comment", "fixture");

        // Act
        var observed = await TarBundleFixture.Compare(bytes, new() { ["stored"] = null });

        // Assert
        observed.ShouldNotBeNull()["stored"].ShouldBe(TarMemberVerdict.Match);
    }

    [Fact]
    public async Task Caps_compressed_and_expanded_bytes_and_counts_physical_headers_and_manifest_entries()
    {
        // Arrange
        var archive = TarFixture.Gzip(new TarEntrySpec("small", "data"));
        Func<Task> compressed = async () => await TarBundleFixture.Compare(archive, maxBytes: 1);
        Func<Task> blocks = async () => await TarBundleFixture.Compare(archive, maxBytes: 600);
        Func<Task> padding = async () => await TarBundleFixture.Compare(TarBundleFixture.Gzip(new byte[1536]), maxBytes: 1024);
        Func<Task> files = async () => await TarBundleFixture.Compare(archive, new() { ["item"] = null }, maxEntries: 0);
        Func<Task> headers = async () => await TarBundleFixture.Compare(archive, maxEntries: 1);

        // Act, Assert
        await compressed.ShouldThrow<InvalidDataException>();
        await blocks.ShouldThrow<InvalidDataException>();
        await padding.ShouldThrow<InvalidDataException>();
        await files.ShouldThrow<InvalidDataException>();
        await headers.ShouldThrow<InvalidDataException>();
    }

    [Fact]
    public async Task Accepts_a_complete_empty_archive_and_keeps_the_callers_stream_open()
    {
        // Arrange
        using var input = new MemoryStream(TarBundleFixture.Gzip(new byte[8192]));

        // Act
        var observed = await TarBundle.Compare(input, new Dictionary<string, string?>(), 8192, 0, TestContext.Current.CancellationToken);

        // Assert
        observed.ShouldNotBeNull().ShouldBeEmpty();
        input.CanRead.ShouldBeTrue();
    }
}
