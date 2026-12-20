namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that the owner, administrator and reader are read exactly, kept apart and validated as strictly as a person.</summary>
public sealed class HomeAssistantSiteAccountTests
{
    [Fact]
    public async Task The_declared_administrator_and_reader_are_read_as_separate_accounts()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();

        // Act
        var site = await HomeAssistantSiteFile.Read(f, f.Declaration());

        // Assert
        site.Administrator.ShouldNotBeNull().Username.ShouldBe(FakeHomeAssistant.AdministratorLogin);
        site.Administrator.PasswordRef.ShouldBe("ADMIN_CREDENTIAL");
        site.Reader.ShouldNotBeNull().Username.ShouldBe(FakeHomeAssistant.ReaderLogin);
        site.Reader.PasswordRef.ShouldBe("READER_CREDENTIAL");
    }

    [Theory]
    [InlineData("username: " + FakeHomeAssistant.AdministratorLogin, "username: " + FakeHomeAssistant.OwnerLogin)]
    [InlineData("username: " + FakeHomeAssistant.ReaderLogin, "username: " + FakeHomeAssistant.AdministratorLogin)]
    [InlineData("username: " + FakeHomeAssistant.ReaderLogin, "username: " + FakeHomeAssistant.OwnerLogin)]
    [InlineData("passwordRef: ADMIN_CREDENTIAL", "passwordRef: OWNER_CREDENTIAL")]
    [InlineData("passwordRef: READER_CREDENTIAL", "passwordRef: ADMIN_CREDENTIAL")]
    [InlineData("passwordRef: READER_CREDENTIAL", "passwordRef: OWNER_CREDENTIAL")]
    [InlineData("username: " + FakeHomeAssistant.AdministratorLogin, "username: Operations")]
    [InlineData("username: " + FakeHomeAssistant.AdministratorLogin, "username: \"ops team\"")]
    [InlineData("username: " + FakeHomeAssistant.AdministratorLogin, "username: \" operations\"")]
    [InlineData("username: " + FakeHomeAssistant.AdministratorLogin, "username: \"\"")]
    [InlineData("name: Declared administrator", "name: \" Declared administrator\"")]
    [InlineData("name: Declared administrator", "name: \"\"")]
    [InlineData("passwordRef: ADMIN_CREDENTIAL", "passwordRef: A=B")]
    [InlineData("name: Declared reader", "name: Declared reader\n  extra: field")]
    [InlineData("passwordRef: READER_CREDENTIAL", "password: literal")]
    public async Task A_colliding_or_unusable_administrator_or_reader_is_refused(string source, string replacement)
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();

        // Act
        var declaration = f.Declaration();

        // Assert
        declaration.ShouldContain(source, StringComparison.Ordinal);
        Func<Task> read = async () => await HomeAssistantSiteFile.Read(f, declaration.Replace(source, replacement, StringComparison.Ordinal));
        await read.ShouldThrow<FormatException>();
    }

    [Theory]
    [InlineData("username: " + FakeHomeAssistant.AdministratorLogin, "username: ")]
    [InlineData("name: Declared administrator", "name: ")]
    [InlineData("username: " + FakeHomeAssistant.OwnerLogin, "username: ")]
    public async Task A_login_or_name_may_be_255_characters_long_but_not_256(string source, string prefix)
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        var declaration = f.Declaration();
        await HomeAssistantSiteFile.Read(f, declaration.Replace(source, prefix + new string('a', 255), StringComparison.Ordinal));

        // Act
        Func<Task> read = async () => await HomeAssistantSiteFile.Read(f, declaration.Replace(source, prefix + new string('a', 256), StringComparison.Ordinal));

        // Assert
        await read.ShouldThrow<FormatException>();
    }

    [Theory]
    [InlineData("backupTarget:\n  name: nas_backups\n  server: nas.example.test\n  path: /export/ha\nrestore:\n  agentId: hassio.nas_backups")]
    [InlineData("backupTarget:\n  name: nas backups\n  server: nas.example.test\n  path: /export/ha")]
    [InlineData("backupTarget:\n  name: nas_backups\n  server: nas.example.test\n  path: export/ha")]
    [InlineData("backupTarget:\n  name: nas_backups\n  server: nas.example.test\n  path: \"/export/with space\"")]
    [InlineData("backupTarget:\n  name: nas_backups\n  server: \"not a host\"\n  path: /export/ha")]
    [InlineData("backupTarget:\n  name: nas_backups\n  server: nas.example.test")]
    [InlineData("restore:\n  agentId: nodot")]
    [InlineData("restore:\n  agentId: a.b.c")]
    [InlineData("restore:\n  agentId: \".local\"")]
    [InlineData("restore:\n  agentId: \"hassio.local \"")]
    [InlineData("restore:\n  agentId: hassio.local\n  other: x")]
    public async Task An_unusable_backup_target_or_restore_section_is_refused_on_its_own(string section)
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();

        // Act
        Func<Task> read = async () => await HomeAssistantSiteFile.Read(f, f.Declaration(null, null, section));

        // Assert
        await read.ShouldThrow<FormatException>();
    }

    [Theory]
    [InlineData("backupTarget:\n  name: nas_backups\n  server: nas.example.test\n  path: /export/ha\nrestore:\n  agentId: hassio.local")]
    [InlineData("restore:\n  agentId: hassio.nas_backups")]
    public async Task A_restore_drill_may_use_any_agent_but_the_archive_location(string section)
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();

        // Act
        var site = await HomeAssistantSiteFile.Read(f, f.Declaration(null, null, section));

        // Assert
        site.Restore.ShouldNotBeNull();
    }
}
