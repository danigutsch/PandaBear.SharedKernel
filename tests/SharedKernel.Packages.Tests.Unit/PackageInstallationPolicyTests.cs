namespace SharedKernel.Packages.Tests.Unit;

/// <summary>Tests the optional <c>installation</c> section of the package declaration.</summary>
[Trait(TestTraitNames.CapabilityName, "Packages")]
public sealed class PackageInstallationPolicyTests
{
    [Fact]
    public async Task Without_an_installation_section_the_defaults_apply()
    {
        // Arrange
        using var repository = ConfigurationRepository.Create("""{"version":1,"packages":{}}""");

        // Act
        var configuration = await PackagesConfiguration.Read(repository.Path, TestContext.Current.CancellationToken);

        // Assert
        configuration.Installation.NpmThroughMise.ShouldBeFalse();
        configuration.Installation.FlatpakRemote.ShouldBe("flathub");
        configuration.Installation.AptWithoutRecommends.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_installation_section_is_read()
    {
        // Arrange
        using var repository = ConfigurationRepository.Create(
            """{"version":1,"packages":{},"installation":{"npm":"mise","flatpakRemote":"example-remote","aptWithoutRecommends":["example-lean"]}}""");

        // Act
        var configuration = await PackagesConfiguration.Read(repository.Path, TestContext.Current.CancellationToken);

        // Assert
        configuration.Installation.NpmThroughMise.ShouldBeTrue();
        configuration.Installation.FlatpakRemote.ShouldBe("example-remote");
        configuration.Installation.AptWithoutRecommends.ShouldHaveSingleItem().Value.ShouldBe("example-lean");
    }

    [Theory]
    [InlineData("""{"npm":"yarn"}""", "$.installation.npm")]
    [InlineData("""{"flatpakRemote":"--user"}""", "$.installation.flatpakRemote")]
    [InlineData("""{"aptWithoutRecommends":["-bad"]}""", "$.installation.aptWithoutRecommends")]
    [InlineData("""{"aptWithoutRecommends":[null]}""", "$.installation.aptWithoutRecommends")]
    public async Task An_invalid_installation_setting_is_refused_with_its_path(string installation, string path)
    {
        // Arrange
        using var repository = ConfigurationRepository.Create($$"""{"version":1,"packages":{},"installation":{{installation}}}""");

        // Act
        Func<Task> act = async () => await PackagesConfiguration.Read(repository.Path, TestContext.Current.CancellationToken);

        // Assert
        var exception = await act.ShouldThrow<InvalidOperationException>();
        exception.Message.ShouldContain(path, StringComparison.Ordinal);
    }
}
