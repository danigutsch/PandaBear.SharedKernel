namespace SharedKernel.SecretScanning.Tests.Unit;

/// <summary>Tests the rule for a password that code or a configuration file sets to a written-out value.</summary>
[Trait(TestTraitNames.CapabilityName, TestTraits.SecretScanningCapability)]
public sealed class AssignedPasswordTests
{
    private const string RuleId = "assigned-password";

    private static readonly SecretScanContext CatalogOnly = new() { CatalogRulesOnly = true };

    private static readonly string Value = TestSecrets.FromAlphabet("abcdefghijkmnpqrstuvwxyzABCDEFGHJKLMNPQRSTUVWXYZ23456789", 14, 501);

    [Theory]
    [InlineData("var password = \"{0}\";")]
    [InlineData("    Password = \"{0}\",")]
    [InlineData("var password = @\"{0}\";")]
    [InlineData("  \"password\": \"{0}\",")]
    [InlineData("  db_password: {0}")]
    [InlineData("  db_password: '{0}'")]
    [InlineData("DB_PASSWORD={0}")]
    [InlineData("export PGPASSWORD='{0}'")]
    [InlineData("SMTP_PASS={0}")]
    [InlineData("passwd = '{0}'")]
    [InlineData("ssh_passphrase := \"{0}\"")]
    [InlineData("if (password == \"{0}\")")]
    [InlineData("<add key=\"SmtpPassword\" value=\"{0}\" />")]
    public void A_password_set_to_a_written_out_value_is_found(string line)
    {
        // Arrange
        string text = "first line\n" + string.Format(System.Globalization.CultureInfo.InvariantCulture, line, Value) + "\nlast line";

        // Act
        var found = SecretScanner.Default.Scan(text, "change", CatalogOnly);

        // Assert
        var secret = found.ShouldHaveSingleItem();
        secret.RuleId.ShouldBe(RuleId);
        secret.Kind.ShouldBe(SecretKind.Password);
        text.Substring(secret.Location.Start, secret.Location.Length).ShouldBe(Value);
    }

    [Theory]
    [InlineData("password = GetPassword();")]
    [InlineData("Password = options.Password;")]
    [InlineData("var password = userPassword;")]
    [InlineData("password = user_password")]
    [InlineData("\"password\": \"${{DB_PASSWORD}}\"")]
    [InlineData("password: {{{{ vault_password }}}}")]
    [InlineData("password: <your-password>")]
    [InlineData("DB_PASSWORD=$DB_PASSWORD")]
    [InlineData("DB_PASSWORD=%DB_PASSWORD%")]
    [InlineData("DB_PASSWORD=changeme")]
    [InlineData("Password = \"********\"")]
    [InlineData("password: example-password-123")]
    [InlineData("password: Sample{0}")]
    [InlineData("password = \"abc12\"")]
    [InlineData("password = \"12345678901\"")]
    [InlineData("password = \"Enter your password\"")]
    [InlineData("PasswordPolicyName = \"{0}\"")]
    [InlineData("PasswordLength = \"{0}\"")]
    [InlineData("password_hash = \"{0}\"")]
    [InlineData("bypass = \"{0}\"")]
    [InlineData("compass = \"{0}\"")]
    [InlineData("PassThrough = \"{0}\"")]
    public void Code_references_placeholders_and_other_names_are_not_passwords(string line)
    {
        // Arrange
        string text = "first line\n" + string.Format(System.Globalization.CultureInfo.InvariantCulture, line, Value) + "\nlast line";

        // Act
        var found = SecretScanner.Default.Scan(text, "change", CatalogOnly);

        // Assert
        found.ShouldBeEmpty();
    }

    [Fact]
    public void A_labeled_password_line_in_a_full_scan_stays_a_labeled_line()
    {
        // Arrange
        string text = "Shared account\nPassword: " + Value + "\nAsk first.";

        // Act
        var found = SecretScanner.Default.Scan(text, "notes", SecretScanContext.None);

        // Assert
        var secret = found.ShouldHaveSingleItem();
        secret.RuleId.ShouldBe(DetectorRuleIds.NotesPassword);
    }
}
