namespace SharedKernel.Packages.Tests.Unit;

/// <summary>Tests the <c>nix</c> section of the declaration.</summary>
[Trait(TestTraitNames.CapabilityName, "Packages")]
public sealed class NixDeclarationTests
{
    private const string Digest = "0123456789abcdef0123456789abcdef0123456789abcdef0123456789ABCDEF";
    private const string Required = $$""" "release":"1.2.3","archiveSha256":"{{Digest}}","installerSha256":"{{Digest}}" """;

    [Fact]
    public async Task Every_member_is_read()
    {
        // Act
        var configuration = await SetupSections.Read(
            $$""" "nix":{ {{Required}},"experimentalFeatures":["nix-command","flakes"],"stateName":"example","archiveDirectory":".cache/nix"}""");

        // Assert
        var nix = configuration.Nix.ShouldNotBeNull();
        nix.Release.ShouldBe("1.2.3");
        nix.ArchiveSha256.ShouldBe(Digest);
        nix.InstallerSha256.ShouldBe(Digest);
        nix.ExperimentalFeatures.ShouldBe(["nix-command", "flakes"]);
        nix.StateName.ShouldBe("example");
        nix.ArchiveDirectory.ShouldBe(".cache/nix");
    }

    [Fact]
    public async Task The_optional_members_have_neutral_defaults()
    {
        // Act
        var configuration = await SetupSections.Read($$""" "nix":{ {{Required}} }""");

        // Assert
        var nix = configuration.Nix.ShouldNotBeNull();
        nix.ExperimentalFeatures.ShouldBeEmpty();
        nix.StateName.ShouldBe("sharedkernel");
        nix.ArchiveDirectory.ShouldBeNull();
    }

    [Fact]
    public async Task Without_the_section_nix_is_not_declared()
    {
        // Act
        var configuration = await SetupSections.Read("\"minimumReleaseAgeDays\":7");

        // Assert
        configuration.Nix.ShouldBeNull();
    }

    [Theory]
    [InlineData("\"1.2.3\"", "\"1.2\"", "release")]
    [InlineData("\"1.2.3\"", "\"1.2.3.4\"", "release")]
    [InlineData("\"1.2.3\"", "\"01.2.3\"", "release")]
    [InlineData("\"1.2.3\"", "\"1.2.3/../x\"", "release")]
    [InlineData("\"1.2.3\"", "\"latest\"", "release")]
    [InlineData("\"archiveSha256\":\"0", "\"archiveSha256\":\"", "archiveSha256")]
    [InlineData("\"installerSha256\":\"0", "\"installerSha256\":\"g", "installerSha256")]
    [InlineData("\"release\"", "\"experimentalFeatures\":[\"flakes\\nbuilders = x\"],\"release\"", "experimentalFeatures[0]")]
    [InlineData("\"release\"", "\"experimentalFeatures\":[\"nix command\"],\"release\"", "experimentalFeatures[0]")]
    [InlineData("\"release\"", "\"experimentalFeatures\":[null],\"release\"", "experimentalFeatures[0]")]
    [InlineData("\"release\"", "\"experimentalFeatures\":[\"flakes\",\"flakes\"],\"release\"", "experimentalFeatures[1]")]
    [InlineData("\"release\"", "\"stateName\":\"../x\",\"release\"", "stateName")]
    [InlineData("\"release\"", "\"stateName\":\"\",\"release\"", "stateName")]
    [InlineData("\"release\"", "\"archiveDirectory\":\"/tmp\",\"release\"", "archiveDirectory")]
    [InlineData("\"release\"", "\"archiveDirectory\":\"../x\",\"release\"", "archiveDirectory")]
    public async Task An_invalid_member_is_refused_with_its_path(string valid, string invalid, string property)
    {
        // Arrange
        var section = Required.Replace(valid, invalid, StringComparison.Ordinal);

        // Act
        var message = await SetupSections.ReadInvalid($"{{{section}}}", "nix");

        // Assert
        message.ShouldStartWith($".config/sharedkernel-packages.json: $.nix.{property} ", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("""{"release":"1.2.3"}""")]
    [InlineData("""{"release":"1.2.3","archiveSha256":null,"installerSha256":null}""")]
    [InlineData("""{"version":1}""")]
    public async Task A_missing_null_or_unknown_member_is_refused(string content)
    {
        // Act
        var message = await SetupSections.ReadInvalid(content, "nix");

        // Assert
        message.ShouldContain("is not valid at", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Editing_the_packages_keeps_the_section()
    {
        // Arrange
        using var repository = SetupSections.Repository($$""" "nix":{ {{Required}},"stateName":"example"}""");
        var edit = await PackageConfigurationEdit.Open(repository.Path, TestContext.Current.CancellationToken);

        // Act
        var replacement = edit.Prepare(PackageManagerKind.Snap, ["example"]);

        // Assert
        await edit.Save(replacement.ShouldNotBeNull(), TestContext.Current.CancellationToken);
        var saved = await PackagesConfiguration.Read(repository.Path, TestContext.Current.CancellationToken);
        saved.Nix.ShouldNotBeNull().StateName.ShouldBe("example");
    }
}
