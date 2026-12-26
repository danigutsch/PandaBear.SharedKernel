namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>Tests which push addresses can hold no credentials.</summary>
public sealed class PushAddressTests
{
    [Theory]
    [InlineData("https://example.invalid/owner/name.git")]
    [InlineData("https://example.invalid:8443/@owner/name.git")]
    [InlineData("ssh://git@example.invalid:22/owner/name.git")]
    [InlineData("git@example.invalid:owner/name.git")]
    [InlineData("git@[2001:db8::1]:owner/name.git")]
    [InlineData("example.invalid:owner/name.git")]
    [InlineData("file:///srv/git/name.git")]
    [InlineData("/srv/git/my name.git")]
    [InlineData("../name.git")]
    [InlineData("C:\\git\\name.git")]
    public void An_address_without_credentials_is_accepted(string address)
    {
        // Act
        var isSafe = PushAddress.IsWithoutCredentials(address);

        // Assert
        isSafe.ShouldBeTrue();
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
    [InlineData("ftp://example.invalid/name.git")]
    [InlineData("ext::sh -c command")]
    [InlineData("https::https://token@example.invalid/name.git")]
    [InlineData("https://example.invalid/first.git\nhttps://example.invalid/second.git")]
    public void An_address_that_could_hold_credentials_or_a_command_is_refused(string address)
    {
        // Act
        var isSafe = PushAddress.IsWithoutCredentials(address);

        // Assert
        isSafe.ShouldBeFalse();
    }
}
