using System.Runtime.Versioning;

namespace SharedKernel.IO.Tests.Unit;

/// <summary>Verifies the creation of a directory that only its owner can use.</summary>
public sealed class PrivateDirectoryTests : IDisposable
{
    private const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    private readonly TemporaryDirectory directory = new();

    /// <inheritdoc />
    public void Dispose() => directory.Dispose();

    [Fact]
    public void A_missing_directory_is_created_for_the_owner_only_and_its_missing_parents_as_any_other_directory()
    {
        // Arrange
        var parent = Path.Join(directory.Path, "parent");
        var path = Path.Join(parent, "private");
        var ordinary = Directory.CreateDirectory(Path.Join(directory.Path, "ordinary")).FullName;

        // Act
        var created = PrivateDirectory.Create(path);

        // Assert
        created.FullName.ShouldBe(path);
        path.ShouldExistAsDirectory();
        if (!OperatingSystem.IsWindows())
        {
            File.GetUnixFileMode(path).ShouldBe(OwnerOnly);
            File.GetUnixFileMode(parent).ShouldBe(File.GetUnixFileMode(ordinary));
        }
    }

    [Fact]
    public void A_directory_that_is_private_already_is_accepted_with_its_content()
    {
        // Arrange
        var path = Path.Join(directory.Path, "private");
        PrivateDirectory.Create(path);
        File.WriteAllText(Path.Join(path, "kept"), "kept");

        // Act
        var again = PrivateDirectory.Create(path);

        // Assert
        again.FullName.ShouldBe(path);
        File.ReadAllText(Path.Join(path, "kept")).ShouldBe("kept");
    }

    [UnixTheory]
    [UnsupportedOSPlatform("windows")]
    [InlineData(OwnerOnly | UnixFileMode.GroupRead)]
    [InlineData(OwnerOnly | UnixFileMode.OtherExecute)]
    [InlineData(UnixFileMode.UserRead | UnixFileMode.UserExecute)]
    public void An_existing_directory_with_another_mode_is_refused_and_keeps_its_mode(UnixFileMode mode)
    {
        // Arrange
        var path = Path.Join(directory.Path, "open");
        Directory.CreateDirectory(path);
        File.SetUnixFileMode(path, mode);
        Action create = () => PrivateDirectory.Create(path);

        // Act
        var exception = create.ShouldThrow<IOException>();

        // Assert
        exception.Message.ShouldContain(path, StringComparison.Ordinal);
        File.GetUnixFileMode(path).ShouldBe(mode);
        File.SetUnixFileMode(path, OwnerOnly);
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public void An_existing_private_directory_with_the_set_group_bit_is_accepted()
    {
        // Arrange
        var path = Path.Join(directory.Path, "inherits-group");
        Directory.CreateDirectory(path);
        File.SetUnixFileMode(path, OwnerOnly | UnixFileMode.SetGroup);

        // Act
        var created = PrivateDirectory.Create(path);

        // Assert
        created.FullName.ShouldBe(path);
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public void A_link_to_a_private_directory_is_refused()
    {
        // Arrange
        var target = Path.Join(directory.Path, "target");
        var link = Path.Join(directory.Path, "link");
        PrivateDirectory.Create(target);
        Directory.CreateSymbolicLink(link, target);
        Action create = () => PrivateDirectory.Create(link);

        // Act
        var exception = create.ShouldThrow<IOException>();

        // Assert
        exception.Message.ShouldContain(link, StringComparison.Ordinal);
    }

    [Fact]
    public void A_file_at_the_path_is_refused()
    {
        // Arrange
        var path = Path.Join(directory.Path, "file");
        File.WriteAllText(path, "content");
        Action create = () => PrivateDirectory.Create(path);

        // Act, Assert
        create.ShouldThrow<IOException>();
    }
}
