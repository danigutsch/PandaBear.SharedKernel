using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests which directories above the root of the repository <see cref="TrustedSource"/> accepts.</summary>
[Trait(TestTraitNames.CapabilityName, "WorkstationConfiguration")]
[SupportedOSPlatform("linux")]
public sealed class TrustedSourceTests
{
    [LinuxTheory]
    [InlineData("0777")]
    [InlineData("0775")]
    public async Task A_directory_above_the_root_that_another_account_can_change_is_not_trusted(string mode)
    {
        // Arrange
        using var parent = ConfiguredRoot.Create("""{ "version": 1 }""");
        var root = ConfiguredRoot.MoveBelow(parent, mode);
        Func<Task> read = async () => await WorkstationConfiguration.ReadTrusted(root, TestContext.Current.CancellationToken);

        // Act
        var exception = await read.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain(
            $"so {parent.Path} above the root must be a directory of the running account or root that no other account can write to", StringComparison.Ordinal);
    }

    [LinuxTheory]
    [InlineData("1777")]
    [InlineData("0755")]
    public async Task A_sticky_or_protected_directory_above_the_root_is_trusted(string mode)
    {
        // Arrange
        using var parent = ConfiguredRoot.Create("""{ "version": 1 }""");
        var root = ConfiguredRoot.MoveBelow(parent, mode);

        // Act
        var configuration = await WorkstationConfiguration.ReadTrusted(root, TestContext.Current.CancellationToken);

        // Assert
        configuration.ShouldNotBeNull();
    }

    [LinuxFact]
    public async Task A_link_above_the_root_is_not_trusted()
    {
        // Arrange
        using var parent = ConfiguredRoot.Create("""{ "version": 1 }""");
        _ = ConfiguredRoot.MoveBelow(parent, "0755");
        using TemporaryDirectory other = new();
        var link = Path.Join(other.Path, "link");
        Directory.CreateSymbolicLink(link, parent.Path);
        Func<Task> read = async () => await WorkstationConfiguration.ReadTrusted(Path.Join(link, "repository"), TestContext.Current.CancellationToken);

        // Act
        var exception = await read.ShouldThrow<IOException>();

        // Assert
        exception.Message.ShouldContain("no part of its path may be a symbolic link", StringComparison.Ordinal);
    }

    [LinuxTheory]
    [InlineData(true, "0755", false, true)]
    [InlineData(false, "0755", true, false)]
    [InlineData(true, "1777", true, true)]
    [InlineData(true, "1777", false, false)]
    [InlineData(false, "1777", true, false)]
    [InlineData(true, "0777", true, false)]
    public void A_sticky_directory_is_trusted_only_above_a_root_of_the_account(bool hasTrustedOwner, string mode, bool ownsRoot, bool expected)
    {
        // Act
        var isTrusted = TrustedStatus.IsTrustedAncestor(hasTrustedOwner, (UnixFileMode)Convert.ToInt32(mode, 8), ownsRoot);

        // Assert
        isTrusted.ShouldBe(expected);
    }
}
