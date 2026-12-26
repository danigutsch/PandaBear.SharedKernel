namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>Tests which push addresses are used.</summary>
public sealed class PushAddressTests
{
    [Theory]
    [InlineData("https://example.invalid/owner/name.git")]
    [InlineData("https://example.invalid:8443/@owner/name.git")]
    [InlineData("ssh://git@example.invalid:22/owner/name.git")]
    [InlineData("git@example.invalid:owner/name.git")]
    [InlineData("git@[2001:db8::1]:owner/name.git")]
    [InlineData("example.invalid:owner/name.git")]
    [InlineData("ssh://git@[2001:db8::1]:2222/owner/name.git")]
    [InlineData("example.invalid:my name.git")]
    public void An_https_or_ssh_address_without_credentials_is_accepted(string address)
    {
        // Act
        var isAccepted = PushAddress.IsAccepted(address);

        // Assert
        isAccepted.ShouldBeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("--receive-pack=touch marker")]
    [InlineData("https://user:password@example.invalid/name.git")]
    [InlineData("https://token@example.invalid/name.git")]
    [InlineData("HTTPS://token@example.invalid/name.git")]
    [InlineData("https:\\\\token@example.invalid\\name.git")]
    [InlineData("https://example.invalid/name.git?token=value")]
    [InlineData("https://example.invalid/name.git#value")]
    [InlineData("ssh://git:password@example.invalid/name.git")]
    [InlineData("ssh://git%3Apassword@example.invalid/name.git")]
    [InlineData("git:password@example.invalid:name.git")]
    [InlineData("http://example.invalid/name.git")]
    [InlineData("git://example.invalid/name.git")]
    [InlineData("file:///srv/git/name.git")]
    [InlineData("/srv/git/my name.git")]
    [InlineData("/srv/git:name.git")]
    [InlineData("../name.git")]
    [InlineData("name.git")]
    [InlineData("C:\\git\\name.git")]
    [InlineData("C:/git/name.git")]
    [InlineData("ssh://-oProxyCommand=x/")]
    [InlineData("ssh://-oProxyCommand=x/name.git")]
    [InlineData("ssh://git@-oProxyCommand=x/name.git")]
    [InlineData("ssh://-git@example.invalid/name.git")]
    [InlineData("-oProxyCommand=x:name.git")]
    [InlineData("git@-oProxyCommand=x:name.git")]
    [InlineData("ssh://example.invalid")]
    [InlineData("https:///name.git")]
    [InlineData("https:/token@example.invalid/name.git")]
    [InlineData("example.invalid:")]
    [InlineData("SSH://example.invalid/name.git")]
    [InlineData("EXT::sh -c command")]
    [InlineData("ext::")]
    [InlineData("fd::17")]
    [InlineData("ftp://example.invalid/name.git")]
    [InlineData("rsync://example.invalid/name.git")]
    [InlineData("rsync:name.git")]
    [InlineData("https://example%2Einvalid/name.git")]
    [InlineData("ssh://git@%2DoProxyCommand=x/name.git")]
    [InlineData("git@example%2Einvalid:name.git")]
    [InlineData("ext::sh -c command")]
    [InlineData("https::https://token@example.invalid/name.git")]
    [InlineData("https://example.invalid/first.git\nhttps://example.invalid/second.git")]
    public void Any_other_address_is_refused(string address)
    {
        // Act
        var isAccepted = PushAddress.IsAccepted(address);

        // Assert
        isAccepted.ShouldBeFalse();
    }

    [Theory]
    [InlineData("ssh://", "@example.invalid/owner/name.git")]
    [InlineData("", "@example.invalid:owner/name.git")]
    public void A_user_name_has_at_most_64_characters(string prefix, string suffix)
    {
        // Act
        var longest = PushAddress.IsAccepted(prefix + new string('u', 64) + suffix);
        var longer = PushAddress.IsAccepted(prefix + new string('u', 65) + suffix);

        // Assert
        longest.ShouldBeTrue();
        longer.ShouldBeFalse();
    }
}
