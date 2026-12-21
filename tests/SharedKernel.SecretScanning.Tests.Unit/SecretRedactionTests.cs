namespace SharedKernel.SecretScanning.Tests.Unit;

/// <summary>Checks that secrets are taken out of a text and that the rest of it stays.</summary>
public sealed class SecretRedactionTests
{
    // Put together here, so that no scanner takes this file for a leak.
    private const string Token = "ghp_" + "1B4rT7kP0qL9sV2xC5mN8zD3fG6hJ1wYe2Ux";
    private const string Content = "MIIEowIBAAKCAQEA" + "1c7yqjKJ0vYxT3mQ" + "9uZ8nB5dL2rW6pHsVfXgEoCkNtRaUiMh";
    private const string KeyStart = "-----BEGIN RSA " + "PRIVATE KEY-----";
    private const string KeyEnd = "-----END RSA " + "PRIVATE KEY-----";

    [Theory]
    [InlineData("Use {0} now.")]
    [InlineData("{{\"text\": \"a\\n{0}\"}}")]
    public void A_token_is_replaced_by_the_name_of_its_rule(string format)
    {
        // Arrange
        var text = string.Format(System.Globalization.CultureInfo.InvariantCulture, format, Token);
        var expected = string.Format(System.Globalization.CultureInfo.InvariantCulture, format, "[removed: github-token]");

        // Act
        var clean = SecretRedaction.Remove(text);

        // Assert
        clean.ShouldBe(expected);
    }

    [Theory]
    [InlineData("before\n" + KeyStart + "\n" + Content + "\n" + KeyEnd + "\nafter", "before\n[removed: private-key]\nafter")]
    [InlineData("before\\n" + KeyStart + "\\n" + Content + "\\n" + KeyEnd + " after", "before\\n[removed: private-key] after")]
    [InlineData("1\tbefore\n2\t" + KeyStart + "\n3\t" + Content + "\n(More lines follow.)", "1\tbefore\n2\t[removed: private-key]\n(More lines follow.)")]
    [InlineData("7\t" + Content + "\n8\t" + KeyEnd + "\n9\tafter", "7\t[removed: private-key]\n9\tafter")]
    public void A_private_key_is_removed_in_every_form_it_is_shown_in(string text, string expected)
    {
        // Act
        var clean = SecretRedaction.Remove(text);

        // Assert
        clean.ShouldBe(expected);
    }

    [Theory]
    [InlineData("")]
    [InlineData("var password = ReadPassword(prompt);")]
    [InlineData("if (text.StartsWith(\"" + KeyStart + "\")) { return Parse(text); }")]
    public void Ordinary_text_stays_as_it_is(string text)
    {
        // Act
        var clean = SecretRedaction.Remove(text);

        // Assert
        clean.ShouldBe(text);
    }

    [Fact]
    public void Text_is_required()
    {
        // Act
        Action remove = static () => SecretRedaction.Remove(null!);

        // Assert
        remove.ShouldThrow<ArgumentNullException>();
    }
}
