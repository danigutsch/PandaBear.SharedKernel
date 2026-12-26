namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>Tests which owners and access rules are trusted.</summary>
[Trait(TestTraitNames.CapabilityName, "WindowsBackupTask")]
public sealed class AccessListTests
{
    private const string Account = WindowsTaskScenario.Sid;
    private const string Everyone = "S-1-1-0";
    private const int GenericAll = 0x10000000;
    private const int GenericReadExecute = unchecked((int)0xa0000000);
    private const int FullControl = 0x001f01ff;

    private static readonly AccessRule Administrators = new(AccessList.Administrators, FullControl, true);
    private static readonly AccessRule LocalSystem = new(AccessList.LocalSystem, GenericAll, true);
    private static readonly AccessRule Owner = new(Account, GenericReadExecute, true);
    private static readonly AccessList Trusted = new(AccessList.Administrators, true, [Administrators, LocalSystem, Owner]);

    /// <summary>Gets access lists of a task that are not trusted.</summary>
    public static TheoryData<string> UntrustedTasks => ["owner", "inherited", "no list", "no administrators", "no system", "weak system", "denied system", "strong account", "everyone"];

    [Fact]
    public void A_task_of_the_administrators_that_its_account_can_only_read_and_run_is_trusted()
    {
        // Act
        var isTrusted = Trusted.IsTrustedTask(Account);

        // Assert
        isTrusted.ShouldBeTrue();
    }

    [Theory]
    [MemberData(nameof(UntrustedTasks))]
    public void Any_other_access_to_a_task_is_not_trusted(string difference)
    {
        // Arrange
        var access = difference switch
        {
            "owner" => Trusted with { Owner = Account },
            "inherited" => Trusted with { Protected = false },
            "no list" => Trusted with { Rules = null },
            "no administrators" => Trusted with { Rules = [LocalSystem, Owner] },
            "no system" => Trusted with { Rules = [Administrators, Owner] },
            "weak system" => Trusted with { Rules = [Administrators, LocalSystem with { Mask = 0x20000 }, Owner] },
            "denied system" => Trusted with { Rules = [Administrators, LocalSystem with { Allow = false }, Owner] },
            "strong account" => Trusted with { Rules = [Administrators, LocalSystem, Owner with { Mask = GenericAll }] },
            _ => Trusted with { Rules = [Administrators, LocalSystem, Owner, new AccessRule(Everyone, 1, true)] },
        };

        // Act
        var isTrusted = access.IsTrustedTask(Account);

        // Assert
        isTrusted.ShouldBeFalse();
    }

    [Theory]
    [InlineData(AccessList.Administrators, true, 0x001200a9, true)]
    [InlineData(AccessList.LocalSystem, true, 0x001200a9, true)]
    [InlineData(Account, true, 0x001200a9, false)]
    [InlineData(null, true, 0x001200a9, false)]
    [InlineData(AccessList.Administrators, false, 0x001200a9, false)]
    [InlineData(AccessList.Administrators, true, 0x00000002, false)]
    [InlineData(AccessList.Administrators, true, 0x40000000, false)]
    [InlineData(AccessList.Administrators, true, 0x00010000, false)]
    public void Only_administrators_may_change_the_installed_files(string? owner, bool isProtected, int usersMask, bool expected)
    {
        // Arrange
        AccessList access = new(owner, isProtected, [Administrators, LocalSystem, new AccessRule("S-1-5-32-545", usersMask, true)]);

        // Act
        var isTrusted = access.IsWritableOnlyByAdministrators;

        // Assert
        isTrusted.ShouldBe(expected);
    }

    [Theory]
    [InlineData(AccessList.LocalSystem, 0x001f01ff, true)]
    [InlineData("S-1-5-32-545", 0x001200a9, false)]
    [InlineData("S-1-5-32-545", 0x00000001, false)]
    [InlineData(AccessList.LocalSystem, 0x001f01ff, false, AccessList.TrustedInstaller)]
    public void Only_administrators_may_read_the_temporary_files(string sid, int mask, bool expected, string owner = AccessList.Administrators)
    {
        // Arrange
        AccessList access = new(owner, true, [Administrators, new AccessRule(sid, mask, true)]);

        // Act
        var isPrivate = access.IsPrivateToAdministrators;

        // Assert
        isPrivate.ShouldBe(expected);
    }

    [Theory]
    [InlineData(AccessList.TrustedInstaller, 0x00000004, false, true)]
    [InlineData(AccessList.Administrators, 0x001200a9, false, true)]
    [InlineData(AccessList.LocalSystem, 0x001301bf, true, true)]
    [InlineData(AccessList.TrustedInstaller, 0x001301bf, false, false)]
    [InlineData(AccessList.TrustedInstaller, 0x00000040, false, false)]
    [InlineData(AccessList.TrustedInstaller, 0x00040000, false, false)]
    [InlineData(Account, 0x001200a9, false, false)]
    public void Nobody_else_may_replace_the_protected_directory(string owner, int usersMask, bool isForContentOnly, bool expected)
    {
        // Arrange
        AccessList access = new(owner, false, [Administrators, LocalSystem, new AccessRule("S-1-5-11", usersMask, true, isForContentOnly)]);

        // Act
        var isTrusted = access.KeepsDirectories;

        // Assert
        isTrusted.ShouldBe(expected);
    }

    [Theory]
    [InlineData(Account, true, Account, true)]
    [InlineData(AccessList.Administrators, true, Account, false)]
    [InlineData(Account, false, Account, false)]
    [InlineData(Account, true, AccessList.Administrators, false)]
    public void Only_the_account_may_have_access_to_the_credentials(string owner, bool isProtected, string other, bool expected)
    {
        // Arrange
        AccessList access = new(owner, isProtected, [new AccessRule(Account, FullControl, true), new AccessRule(other, 1, true)]);

        // Act
        var isPrivate = access.IsPrivateTo(Account);

        // Assert
        isPrivate.ShouldBe(expected);
    }

    [Fact]
    public void A_link_is_never_trusted()
    {
        // Arrange
        AccessList access = new(AccessList.Administrators, true, [Administrators], IsLink: true);

        // Act
        bool[] trusted = [access.IsWritableOnlyByAdministrators, access.KeepsDirectories, access.IsPrivateTo(AccessList.Administrators)];

        // Assert
        trusted.ShouldBe([false, false, false]);
    }

    [Fact]
    public void A_file_without_rules_is_not_trusted()
    {
        // Arrange
        AccessList access = new(AccessList.Administrators, true, null);

        // Act
        bool[] trusted = [access.IsWritableOnlyByAdministrators, access.KeepsDirectories, access.IsPrivateTo(AccessList.Administrators)];

        // Assert
        trusted.ShouldBe([false, false, false]);
    }
}
