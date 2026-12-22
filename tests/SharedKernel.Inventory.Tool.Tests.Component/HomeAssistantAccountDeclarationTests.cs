namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that the people and camera sections are validated completely before any credential is read or request is sent.</summary>
public sealed class HomeAssistantAccountDeclarationTests
{
    [Theory]
    [InlineData("username: alex", "username: Alex")]
    [InlineData("username: alex", "username: emergency")]
    [InlineData("username: alex", "username: blake")]
    [InlineData("username: alex", "username: 'a lex'")]
    [InlineData("passwordRef: PERSON_ALEX", "passwordRef: PERSON_BLAKE")]
    [InlineData("passwordRef: PERSON_ALEX", "passwordRef: OWNER_CREDENTIAL")]
    [InlineData("username: alex", "username: " + FakeHomeAssistant.AdministratorLogin)]
    [InlineData("username: alex", "username: " + FakeHomeAssistant.ReaderLogin)]
    [InlineData("passwordRef: PERSON_ALEX", "passwordRef: ADMIN_CREDENTIAL")]
    [InlineData("passwordRef: PERSON_ALEX", "passwordRef: READER_CREDENTIAL")]
    [InlineData("passwordRef: PERSON_ALEX", "passwordRef: A=B")]
    [InlineData("name: Alex Example", "name: ' Alex'")]
    [InlineData("name: Alex Example", "name: Alex Example\n    extra: field")]
    [InlineData("passwordRef: PERSON_ALEX", "password: literal")]
    [InlineData("people:", "people: !tagged")]
    [InlineData("people:", "people: []")]
    [InlineData("people:", "people: alex")]
    public async Task An_unusable_people_declaration_is_refused_before_any_credential_or_request(string source, string replacement)
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();

        // Act
        var people = HomeAssistantApplianceFixture.People.Replace(source, replacement, StringComparison.Ordinal);
        var applyRun = await f.Run("accounts", "apply", f.Declaration(people));

        // Assert
        applyRun.ShouldNotLeakSecrets();
        applyRun.ShouldHaveRevokedEveryGrant();
        applyRun.ExitCode.ShouldBe(2);
        f.SecretReads.ShouldBeEmpty();
        f.Appliance.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Exactly_fifty_people_are_accepted()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        var people = "people:\n" + string.Concat(Enumerable.Range(0, 50).Select(static i => $"  - username: p{i}\n    name: P {i}\n    passwordRef: REF_{i}\n"));

        // Act
        var site = await HomeAssistantSiteFile.Read(f, f.Declaration(people));

        // Assert
        site.People.ShouldNotBeNull().Count.ShouldBe(50);
    }

    [Theory]
    [InlineData("username: alex", "username: ")]
    [InlineData("name: Alex Example", "name: ")]
    public async Task A_person_login_or_name_may_be_255_characters_long_but_not_256(string source, string prefix)
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();

        // Act
        var declaration = f.Declaration();
        var site = await HomeAssistantSiteFile.Read(f, declaration.Replace(source, prefix + new string('a', 255), StringComparison.Ordinal));

        // Assert
        site.People.ShouldNotBeNull().Count.ShouldBe(2);
        Func<Task> read = async () => await HomeAssistantSiteFile.Read(f, declaration.Replace(source, prefix + new string('a', 256), StringComparison.Ordinal));
        await read.ShouldThrow<FormatException>();
    }

    [Fact]
    public async Task More_than_fifty_people_are_refused()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();

        // Act
        var people = "people:\n" + string.Concat(Enumerable.Range(0, 51).Select(static i => $"  - username: p{i}\n    name: P {i}\n    passwordRef: REF_{i}\n"));
        var planRun = await f.Run("accounts", "plan", f.Declaration(people));

        // Assert
        planRun.ShouldNotLeakSecrets();
        planRun.ShouldHaveRevokedEveryGrant();
        planRun.ExitCode.ShouldBe(2);
        f.Appliance.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_site_without_a_people_section_is_refused_by_the_account_commands_only()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();

        // Act
        var declaration = f.Declaration(people: string.Empty);
        var planRun = await f.Run("accounts", "plan", declaration);

        // Assert
        planRun.ShouldNotLeakSecrets();
        planRun.ShouldHaveRevokedEveryGrant();
        planRun.ExitCode.ShouldBe(2);
        f.Appliance.Requests.ShouldBeEmpty();
        var secondPlanRun = await f.Run("camera", "plan", declaration);
        secondPlanRun.ShouldNotLeakSecrets();
        secondPlanRun.ShouldHaveRevokedEveryGrant();
        secondPlanRun.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task The_extended_declaration_still_reads_as_an_owner_and_location_site()
    {
        // Arrange
        using var f = new HomeAssistantApplianceFixture();
        using var directory = new TemporaryDirectory();
        var path = Path.Join(directory.Path, "site.yml");
        await File.WriteAllTextAsync(path, f.Declaration(), TestContext.Current.CancellationToken);

        // Act
        var site = await HomeAssistantSite.Read(path, TestContext.Current.CancellationToken);

        // Assert
        site.Username.ShouldBe("emergency");
        site.People.ShouldNotBeNull().Count.ShouldBe(2);
        site.Camera.ShouldNotBeNull().Port.ShouldBe(4444);
    }
}
