using System.Diagnostics;
using System.Runtime.Versioning;

namespace SharedKernel.IO.Tests.Unit;

/// <summary>Tests which group counts as the private one of an account, and that <see cref="UnixFileStatus.SharedMode"/> follows it.</summary>
[Trait(TestTraitNames.CapabilityName, "UnixFileStatus")]
[SupportedOSPlatform("linux")]
public sealed class PrivateGroupTests(TemporaryDirectory directory) : IClassFixture<TemporaryDirectory>
{
    private const string Account = "example:x:1000:1000:Example:/home/example:/bin/bash";
    private const string Other = "other:x:1001:1001::/home/other:/bin/bash";

    [Theory]
    [InlineData("example:x:1000:")]
    [InlineData("example:x:1000:example")]
    public void A_group_that_only_the_account_is_in_is_private(string group)
    {
        // Act
        var found = PrivateGroup.Find(1000, [Account, Other], ["root:x:0:", group, "other:x:1001:"]);

        // Assert
        found.ShouldBe(1000u);
    }

    [Theory]
    [InlineData(Account, Other, "example:x:1000:other")]
    [InlineData(Account, Other, "example:x:1000:example,other")]
    [InlineData(Account, "other:x:1001:1000::/home/other:/bin/bash", "example:x:1000:")]
    [InlineData(Account, "alias:x:1000:1000::/home/alias:/bin/bash", "example:x:1000:")]
    [InlineData(Account, Other, "users:x:1000:")]
    [InlineData(Account, Other, "example:x:1000")]
    [InlineData(Account, Other, "example:x:1002:")]
    [InlineData("example:x:1000:0::/home/example:/bin/bash", Other, "example:x:0:")]
    [InlineData("absent:x:1002:1002::/home/absent:/bin/bash", Other, "example:x:1000:")]
    public void A_group_that_another_account_can_be_in_is_not_private(string account, string other, string group)
    {
        // Act
        var found = PrivateGroup.Find(1000, [account, other], [group]);

        // Assert
        found.ShouldBeNull();
    }

    [Fact]
    public void Two_groups_with_one_number_are_not_private()
    {
        // Act
        var found = PrivateGroup.Find(1000, [Account], ["example:x:1000:", "alias:x:1000:other"]);

        // Assert
        found.ShouldBeNull();
    }

    [Fact(SkipType = typeof(PrivateGroupProbe), SkipUnless = nameof(PrivateGroupProbe.IsPresent), Skip = "The account that runs the tests has no private group.")]
    public void The_right_of_a_private_group_is_no_right_of_others()
    {
        // Arrange
        const UnixFileMode Others = UnixFileMode.GroupWrite | UnixFileMode.OtherWrite;
        var path = UnixFiles.Create(directory.Path, "private", UnixFileMode.UserRead | Others);
        using var handle = File.OpenHandle(path);

        // Act
        var named = UnixFileStatus.ReadPath(path);
        var held = UnixFileStatus.Read(handle);

        // Assert
        named.Mode.ShouldBe(UnixFileMode.UserRead | Others);
        named.SharedMode.ShouldBe(UnixFileMode.UserRead | UnixFileMode.OtherWrite);
        held.SharedMode.ShouldBe(named.SharedMode);
    }

    [Fact(SkipType = typeof(PrivateGroupProbe), SkipUnless = nameof(PrivateGroupProbe.HasAccessLists), Skip = "The account has no private group, or setfacl is not installed.")]
    public void An_access_list_for_another_account_keeps_the_right_of_the_group()
    {
        // Arrange
        var path = UnixFiles.Create(directory.Path, "listed", UnixFileMode.UserRead | UnixFileMode.GroupWrite);
        using (var process = Process.Start(PrivateGroupProbe.AccessListProgram, ["-m", "u:65534:rw", path]))
        {
            process.WaitForExit();
            process.ExitCode.ShouldBe(0);
        }

        using var handle = File.OpenHandle(path);

        // Act
        var named = UnixFileStatus.ReadPath(path);
        var held = UnixFileStatus.Read(handle);

        // Assert
        named.SharedMode.HasFlag(UnixFileMode.GroupWrite).ShouldBeTrue();
        held.SharedMode.HasFlag(UnixFileMode.GroupWrite).ShouldBeTrue();
    }
}
