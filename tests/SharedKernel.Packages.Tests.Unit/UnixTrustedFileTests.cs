using System.Runtime.Versioning;
using SharedKernel.IO;
using static SharedKernel.Packages.Tests.Unit.UnixTrustedFileScenario;

namespace SharedKernel.Packages.Tests.Unit;

/// <summary>Tests the check by path that macOS uses. It works on every Unix, so these tests run on Linux too.</summary>
[Trait(TestTraitNames.CapabilityName, "Packages")]
[SupportedOSPlatform("linux")]
public sealed class UnixTrustedFileTests
{
    [LinuxTheory]
    [InlineData(7, "content")]
    [InlineData(6, null)]
    public async Task A_file_of_the_account_is_read_up_to_the_limit(int limit, string? expected)
    {
        // Arrange
        using UnixTrustedFileScenario scenario = new();

        // Act
        var content = await scenario.Read(limit);

        // Assert
        content.ShouldBe(expected);
    }

    [LinuxTheory]
    [InlineData("", UnixFileMode.GroupWrite, "the root of the repository")]
    [InlineData("one", UnixFileMode.OtherWrite, "one")]
    [InlineData("one/two", UnixFileMode.GroupWrite, "one/two")]
    [InlineData(Name, UnixFileMode.GroupWrite, Name)]
    [InlineData(Name, UnixFileMode.OtherWrite, Name)]
    public async Task A_path_that_another_account_can_change_is_refused(string path, UnixFileMode mode, string name)
    {
        // Arrange
        using UnixTrustedFileScenario scenario = new();
        scenario.Allow(path, mode);
        Func<Task> read = async () => _ = await scenario.Read();

        // Act
        var exception = await read.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe($"{Use}, so {name} must belong to the running account or root, and neither its group nor others may write to it.");
    }

    [LinuxFact]
    public async Task A_directory_above_the_root_that_another_account_can_change_is_refused()
    {
        // Arrange
        using UnixTrustedFileScenario scenario = new();
        scenario.Allow(string.Empty, UnixFileMode.GroupWrite);
        Func<Task> read = async () =>
            _ = await UnixTrustedFile.Read(scenario.PathOf("one"), RepositoryPath.Parse("two/file"), Use, 7, TestContext.Current.CancellationToken);

        // Act
        var exception = await read.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldStartWith($"{Use}, so {scenario.Root} above the root must be a directory", StringComparison.Ordinal);
    }

    [LinuxTheory]
    [InlineData("one", "directory")]
    [InlineData("one/two", "directory")]
    [InlineData(Name, "regular file")]
    public async Task A_link_is_refused(string path, string kind)
    {
        // Arrange
        using UnixTrustedFileScenario scenario = new();
        var link = scenario.PathOf(path);
        Directory.Move(link, link + ".target");
        File.CreateSymbolicLink(link, link + ".target");
        Func<Task> read = async () => _ = await scenario.Read();

        // Act
        var exception = await read.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe($"{path} must be a {kind}, not a link.");
    }

    [LinuxFact]
    public async Task A_linked_root_is_refused()
    {
        // Arrange
        using UnixTrustedFileScenario scenario = new();
        Directory.CreateSymbolicLink(scenario.PathOf("link"), scenario.PathOf("one"));
        Func<Task> read = async () =>
            _ = await UnixTrustedFile.Read(scenario.PathOf("link"), RepositoryPath.Parse("two/file"), Use, 7, TestContext.Current.CancellationToken);

        // Act
        var exception = await read.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe("the root of the repository must be a directory, not a link.");
    }

    [LinuxFact]
    public void A_file_that_was_exchanged_after_its_check_is_refused()
    {
        // Arrange
        using UnixTrustedFileScenario scenario = new();
        var expected = UnixFileStatus.ReadPath(scenario.FilePath);
        File.Move(scenario.FilePath, scenario.FilePath + ".old");
        File.WriteAllText(scenario.FilePath, "content");
        Action open = () => UnixTrustedFile.Open(scenario.FilePath, expected, Name, Use).Dispose();

        // Act
        var exception = open.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe($"{Name} changed while it was read.");
    }

    [LinuxFact]
    public void A_file_whose_permissions_changed_after_its_check_is_refused()
    {
        // Arrange
        using UnixTrustedFileScenario scenario = new();
        var expected = UnixFileStatus.ReadPath(scenario.FilePath);
        scenario.Allow(Name, UnixFileMode.OtherWrite);
        Action open = () => UnixTrustedFile.Open(scenario.FilePath, expected, Name, Use).Dispose();

        // Act
        var exception = open.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("neither its group nor others may write to it", StringComparison.Ordinal);
    }
}
