namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests which Windows access control lists count as private, on every platform.</summary>
[Trait(TestTraitNames.CapabilityName, "Engine")]
public sealed class EngineAccessListTests
{
    private const string Account = "S-1-5-21-1-2-3-1001";
    private const string Users = "S-1-5-32-545";
    private const string Administrators = "S-1-5-32-544";
    private const uint FullControl = 0x001F01FF;
    private const uint Read = 0x00120089;

    private static readonly EngineAccessRule Own = new(Account, FullControl, IsAllowed: true, IsForContentOnly: false);
    private static readonly EngineAccessList Private = new(Account, IsProtected: true, IsLink: false, [Own]);

    [Fact]
    public void A_list_with_only_the_account_is_private()
    {
        // Act
        var isPrivate = Private.IsPrivateTo(Account, isDirectory: true);

        // Assert
        isPrivate.ShouldBeTrue();
    }

    [Theory]
    [InlineData("other-owner")]
    [InlineData("no-owner")]
    [InlineData("inherits")]
    [InlineData("link")]
    [InlineData("other-reader")]
    [InlineData("administrators")]
    [InlineData("denied")]
    [InlineData("content-only")]
    [InlineData("no-rule")]
    public void Any_other_access_makes_a_directory_not_private(string kind)
    {
        // Arrange
        var list = kind switch
        {
            "other-owner" => Private with { Owner = Users },
            "no-owner" => Private with { Owner = null },
            "inherits" => Private with { IsProtected = false },
            "link" => Private with { IsLink = true },
            "other-reader" => Private with { Rules = [Own, Own with { Account = Users, Rights = Read }] },
            "administrators" => Private with { Rules = [Own, Own with { Account = Administrators }] },
            "denied" => Private with { Rules = [Own, Own with { IsAllowed = false, Rights = Read }] },
            "content-only" => Private with { Rules = [Own with { IsForContentOnly = true }] },
            _ => Private with { Rules = [] },
        };

        // Act
        var isPrivate = list.IsPrivateTo(Account, isDirectory: true);

        // Assert
        isPrivate.ShouldBeFalse();
    }

    [Fact]
    public void A_file_may_take_its_only_rule_from_its_private_directory()
    {
        // Act
        var isPrivate = (Private with { IsProtected = false }).IsPrivateTo(Account, isDirectory: false);

        // Assert
        isPrivate.ShouldBeTrue();
    }

    [Theory]
    [InlineData(Account, Users, Read, true)]
    [InlineData(Administrators, Administrators, FullControl, true)]
    [InlineData("S-1-5-18", "S-1-5-18", FullControl, true)]
    [InlineData(Users, Account, FullControl, false)]
    [InlineData(Account, Users, 0x00000002u, false)]
    [InlineData(Account, Users, 0x00040000u, false)]
    [InlineData(Account, Users, 0x40000000u, false)]
    [InlineData(Account, Users, 0x00010000u, false)]
    [InlineData(Account, Users, 0x00000040u, false)]
    [InlineData(Account, Users, 0x00080000u, false)]
    [InlineData(Account, Users, 0x10000000u, false)]
    public void A_directory_on_the_way_is_trusted_when_no_other_account_can_change_it(string owner, string account, uint rights, bool expected)
    {
        // Arrange
        EngineAccessList list = new(owner, IsProtected: false, IsLink: false, [Own, new EngineAccessRule(account, rights, IsAllowed: true, IsForContentOnly: false)]);

        // Act
        var isTrusted = list.IsTrustedAncestor(Account);

        // Assert
        isTrusted.ShouldBe(expected);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void An_entry_that_gives_no_access_to_the_directory_itself_does_not_matter(bool isAllowed, bool isForContentOnly)
    {
        // Arrange
        EngineAccessList list = new(Account, IsProtected: false, IsLink: false, [Own, new EngineAccessRule(Users, FullControl, isAllowed, isForContentOnly)]);

        // Act
        var isTrusted = list.IsTrustedAncestor(Account);

        // Assert
        isTrusted.ShouldBeTrue();
    }

    [Fact]
    public void A_junction_on_the_way_is_not_trusted()
    {
        // Act
        var isTrusted = (Private with { IsLink = true }).IsTrustedAncestor(Account);

        // Assert
        isTrusted.ShouldBeFalse();
    }

    [Theory]
    [InlineData("own", true)]
    [InlineData("inherited-administrators", true)]
    [InlineData("other-reader", false)]
    [InlineData("other-owner", false)]
    [InlineData("link", false)]
    public void Only_a_file_without_access_for_another_account_is_closed(string kind, bool expected)
    {
        // Arrange
        var list = kind switch
        {
            "own" => Private,
            "inherited-administrators" => Private with { IsProtected = false, Rules = [Own, Own with { Account = Administrators }] },
            "other-reader" => Private with { Rules = [Own, Own with { Account = Users, Rights = Read }] },
            "other-owner" => Private with { Owner = Users },
            _ => Private with { IsLink = true },
        };

        // Act
        var isClosed = list.IsClosedToOthers(Account);

        // Assert
        isClosed.ShouldBe(expected);
    }

    [Theory]
    [InlineData("S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464", true)]
    [InlineData(Administrators, true)]
    [InlineData(Users, false)]
    [InlineData("S-1-5-80-1", false)]
    public void Only_a_program_may_also_belong_to_the_installer_of_windows(string account, bool expected)
    {
        // Arrange
        EngineAccessList list = new(account, IsProtected: false, IsLink: false, [Own, new EngineAccessRule(account, FullControl, IsAllowed: true, IsForContentOnly: false)]);

        // Act
        var isProgram = list.IsTrustedProgram(Account);
        var isAncestor = list.IsTrustedAncestor(Account);

        // Assert
        isProgram.ShouldBe(expected);
        isAncestor.ShouldBe(account == Administrators);
    }
}
