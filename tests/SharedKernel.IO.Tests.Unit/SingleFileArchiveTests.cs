using System.Formats.Tar;
using System.IO.Compression;
using System.Text;

namespace SharedKernel.IO.Tests.Unit;

/// <summary>Exercises the strict regular-file contract shared by tar and ZIP installers.</summary>
public sealed class SingleFileArchiveTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Sole_member_is_returned_at_the_exact_limit(bool zip)
    {
        // Arrange
        using var archive = SingleFileArchiveFixture.Create(zip, "tool");

        // Act
        var bytes = await SingleFileArchiveFixture.Read(zip, archive, 6);

        // Assert
        Encoding.UTF8.GetString(bytes).ShouldBe("binary");
        archive.CanRead.ShouldBeTrue();
    }

    [Theory]
    [InlineData(true, "")]
    [InlineData(false, "")]
    [InlineData(true, "Tool")]
    [InlineData(false, "Tool")]
    [InlineData(true, "tool,tool")]
    [InlineData(false, "tool,tool")]
    [InlineData(true, "readme,tool")]
    [InlineData(true, "tool,readme")]
    public async Task Missing_or_additional_entries_are_rejected(bool zip, string names)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(names);
        using var archive = SingleFileArchiveFixture.Create(zip, names.Split(',', StringSplitOptions.RemoveEmptyEntries));

        // Act & Assert
        Func<Task> read = async () => await SingleFileArchiveFixture.Read(zip, archive, 6);
        await read.ShouldThrow<InvalidDataException>();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Oversized_member_is_rejected(bool zip)
    {
        // Arrange
        using var archive = SingleFileArchiveFixture.Create(zip, "tool");

        // Act & Assert
        Func<Task> read = async () => await SingleFileArchiveFixture.Read(zip, archive, 5);
        await read.ShouldThrow<InvalidDataException>();
    }

    [Fact]
    public async Task Tar_link_with_matching_name_is_rejected()
    {
        // Arrange
        using var archive = TarFixture.Create(new TarEntrySpec("tool", Type: TarEntryType.SymbolicLink, LinkName: "target"));

        // Act & Assert
        Func<Task> read = async () => await SingleFileArchiveFixture.Read(false, archive, 6);
        await read.ShouldThrow<InvalidDataException>();
    }

    [Theory]
    [InlineData((int)FileAttributes.Directory)]
    [InlineData((int)FileAttributes.ReparsePoint)]
    [InlineData((int)FileAttributes.Device)]
    [InlineData(unchecked((int)0xA1FF0000))]
    public async Task Zip_non_file_with_matching_name_is_rejected(int attributes)
    {
        // Arrange
        using var archive = new MemoryStream();
        using (var zip = new ZipArchive(archive, ZipArchiveMode.Create, leaveOpen: true))
        {
            zip.CreateEntry("tool").ExternalAttributes = attributes;
        }

        archive.Position = 0;

        // Act & Assert
        Func<Task> read = async () => await SingleFileArchiveFixture.Read(true, archive, 6);
        await read.ShouldThrow<InvalidDataException>();
    }
}
