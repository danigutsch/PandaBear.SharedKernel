using SharedKernel.Vault.Model;

namespace SharedKernel.Vault.Import.Tests.Unit;

/// <summary>Tests that the vault file reader picks the reader for a file's format and reports unreadable input.</summary>
public sealed class VaultFileReaderTests
{
    [Fact]
    public void Check_input_accepts_a_supported_password_protected_export()
    {
        // Arrange
        using var vault = new VaultExportScenario();
        string path = vault.Sample("bitwarden-protected");

        // Act
        var format = VaultFileReader.CheckInput(path);

        // Assert
        format.ShouldBe(VaultFileFormat.BitwardenJsonPasswordProtected);
    }

    [Theory]
    [InlineData("bitwarden-restricted", "account-restricted")]
    [InlineData("other-text", "not recognized")]
    public void Check_input_rejects_unreadable_formats_with_the_reader_message(string sample, string message)
    {
        // Arrange
        using var vault = new VaultExportScenario();
        string path = vault.Sample(sample);
        Action check = () => _ = VaultFileReader.CheckInput(path);

        // Act
        var exception = check.ShouldThrow<InvalidDataException>();

        // Assert
        exception.Message.ShouldContain(message, StringComparison.Ordinal);
    }

    [Fact]
    public void Check_input_rejects_an_incomplete_protected_envelope()
    {
        // Arrange
        using var vault = new VaultExportScenario();
        string path = vault.Write("protected.json", """{"encrypted":true,"passwordProtected":true}""");
        Action check = () => _ = VaultFileReader.CheckInput(path);

        // Act, Assert
        check.ShouldThrow<InvalidDataException>();
    }

    [Theory]
    [InlineData("keeper-json", "keeper")]
    [InlineData("keeper-csv", "keeper")]
    [InlineData("bitwarden-json", "bitwarden")]
    [InlineData("bitwarden-csv", "bitwarden")]
    public void Read_dispatches_to_the_reader_for_the_detected_format(string sample, string provider)
    {
        // Arrange
        using var vault = new VaultExportScenario();
        string path = vault.Sample(sample);

        // Act
        var result = VaultFileReader.Instance.Read(path, _ => throw new InvalidOperationException("No password expected."));

        // Assert
        result.Export.Items.ShouldNotBeEmpty();
        result.Export.Items.ShouldAllSatisfy(item => item.Origin.Provider.ShouldBe(provider));
    }

    [Theory]
    [InlineData(1, "1 item in the trash was skipped. Restore it in Bitwarden and export again to keep it.")]
    [InlineData(2, "2 items in the trash were skipped. Restore them in Bitwarden and export again to keep them.")]
    public void Read_warns_about_the_items_in_the_trash_that_it_skips(int deleted, string warning)
    {
        // Arrange
        using var vault = new VaultExportScenario();
        string path = vault.BitwardenExportWithTrash(deleted);

        // Act
        var result = VaultFileReader.Instance.Read(path, _ => throw new InvalidOperationException("No password expected."));

        // Assert
        result.Export.Items.ShouldHaveSingleItem().Name.ShouldBe("Kept");
        result.Warnings.ShouldBe([warning]);
    }

    [Fact]
    public void Read_password_protected_export_asks_for_the_file_password_by_file_name()
    {
        // Arrange
        using var vault = new VaultExportScenario();
        string path = vault.Sample("bitwarden-protected");
        var asked = new List<string>();

        // Act
        var result = VaultFileReader.Instance.Read(path, name =>
        {
            asked.Add(name);
            return "fixture password";
        });

        // Assert
        asked.ShouldBe(["protected.json"]);
        result.Export.Items.ShouldNotBeEmpty();
    }

    [Fact]
    public void Read_account_restricted_export_throws_with_explanation()
    {
        // Arrange
        using var vault = new VaultExportScenario();
        string path = vault.Sample("bitwarden-restricted");
        var action = () => VaultFileReader.Instance.Read(path, _ => "unused");

        // Act
        var exception = action.ShouldThrow<InvalidDataException>();

        // Assert
        exception.Message.ShouldContain("account-restricted", StringComparison.Ordinal);
    }

    [Fact]
    public void Read_unknown_format_throws_invalid_data()
    {
        // Arrange
        using var vault = new VaultExportScenario();
        string path = vault.Sample("other-text");
        var action = () => VaultFileReader.Instance.Read(path, _ => "unused");

        // Act, Assert
        action.ShouldThrow<InvalidDataException>();
    }

    [Fact]
    public void Read_reports_an_input_that_is_a_directory_by_its_path()
    {
        // Arrange
        using var vault = new VaultExportScenario();
        string path = vault.DirectoryNamedExport();
        var action = () => VaultFileReader.Instance.Read(path, _ => "unused");

        // Act
        var exception = action.ShouldThrow<IOException>();

        // Assert
        exception.Message.ShouldContain(path, StringComparison.Ordinal);
        exception.Message.ShouldContain("is a directory", StringComparison.Ordinal);
    }

    [Fact]
    public void Read_rejects_files_larger_than_the_input_cap_before_reading()
    {
        // Arrange
        using var vault = new VaultExportScenario();
        string path = vault.FileOverTheInputCap();
        var action = () => VaultFileReader.Instance.Read(path, _ => "unused");

        // Act
        var exception = action.ShouldThrow<InvalidDataException>();

        // Assert
        exception.Message.ShouldContain("too large", StringComparison.Ordinal);
    }

    [Fact]
    public void Read_zip_exports_return_items_from_the_archive()
    {
        // Arrange
        using var vault = new VaultExportScenario();
        string keeper = vault.Write("keeper.zip", TestZip.Create(
            ("export.json", TestZip.Utf8("""{"records":[{"uid":"u","title":"Zipped","login":"x"}]}"""))));

        // Act
        var result = VaultFileReader.Instance.Read(keeper, _ => "unused");

        // Assert
        result.Export.Items.ShouldHaveSingleItem().Type.ShouldBe(VaultItemType.Login);
    }
}
