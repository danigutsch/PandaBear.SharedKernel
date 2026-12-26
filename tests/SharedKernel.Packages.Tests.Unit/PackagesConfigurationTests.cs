namespace SharedKernel.Packages.Tests.Unit;

/// <summary>Tests reading and validating <c>.config/sharedkernel-packages.json</c>.</summary>
[Trait(TestTraitNames.CapabilityName, "Packages")]
public sealed class PackagesConfigurationTests
{
    private static readonly CancellationToken Cancel = TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_valid_configuration_gives_the_declared_packages_and_the_age()
    {
        // Arrange
        using var repository = ConfigurationRepository.Create("""{"version":1,"packages":{"cargo":["bat","ripgrep=14.1.0"],"apt":["git"]},"minimumReleaseAgeDays":7}""");

        // Act
        var configuration = await PackagesConfiguration.Read(repository.Path, Cancel);

        // Assert
        configuration.Packages.Managers.ShouldBe([PackageManagerKind.Apt, PackageManagerKind.Cargo]);
        configuration.Packages.For(PackageManagerKind.Cargo).Select(static r => r.ToString()).ShouldBe(["bat", "ripgrep=14.1.0"]);
        configuration.MinimumReleaseAge.ShouldBe(PackageFactory.Age(7));
    }

    [Fact]
    public async Task Without_an_age_the_age_is_null()
    {
        // Arrange
        using var repository = ConfigurationRepository.Create("""{"version":1,"packages":{}}""");

        // Act
        var configuration = await PackagesConfiguration.Read(repository.Path, Cancel);

        // Assert
        configuration.MinimumReleaseAge.ShouldBeNull();
    }

    [Theory]
    [InlineData("""{"version":2,"packages":{}}""", "$.version must be 1.")]
    [InlineData("""{"version":1,"packages":{},"minimumReleaseAgeDays":3651}""", "$.minimumReleaseAgeDays must be from 0 to 3650.")]
    [InlineData("""{"version":1,"packages":{"pip":["x"]}}""", "$.packages.pip is not a known package manager")]
    [InlineData("""{"version":1,"packages":{"apt":null}}""", "$.packages.apt must be a list of package names, not null.")]
    [InlineData("""{"version":1,"packages":{"apt":[null]}}""", "$.packages.apt[0] must be a package name, not null.")]
    [InlineData("""{"version":1,"packages":{"apt":["git="]}}""", "$.packages.apt[0] must have a valid version after '='.")]
    [InlineData("""{"version":1,"packages":{"apt":["git"],"brew":["git"]}}""", "$.packages gives a package more than one owner:")]
    public async Task An_invalid_configuration_names_the_file_and_the_JSON_path(string json, string expected)
    {
        // Arrange
        using var repository = ConfigurationRepository.Create(json);
        Func<Task> read = async () => await PackagesConfiguration.Read(repository.Path, Cancel);

        // Act
        var exception = await read.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldStartWith(".config/sharedkernel-packages.json: " + expected, StringComparison.Ordinal);
    }

    [LinuxTheory]
    [InlineData("link")]
    [InlineData("link/nested")]
    public async Task A_root_with_a_link_in_its_path_is_refused(string root)
    {
        // Arrange
        using var repository = ConfigurationRepository.Create("""{"version":1,"packages":{}}""");
        ConfigurationRepository.Write(repository.Path, "nested/" + PackagesConfiguration.RelativePath, """{"version":1,"packages":{}}"""u8.ToArray());
        using TemporaryDirectory other = new();
        Directory.CreateSymbolicLink(Path.Combine(other.Path, "link"), repository.Path);
        Func<Task> read = async () => await PackagesConfiguration.Read(Path.Combine(other.Path, root), Cancel);

        // Act
        var exception = await read.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe(".config/sharedkernel-packages.json: The path of the root leads through a symbolic link. Resolve it once, and pass the result to every read.");
    }

    [Fact]
    public async Task A_null_root_is_rejected()
    {
        // Arrange
        Func<Task> read = static async () => await PackagesConfiguration.Read(null!, Cancel);

        // Act, Assert
        await read.ShouldThrow<ArgumentNullException>();
    }
}
