using System.Xml.Linq;

namespace SharedKernel.Versioning.Tests.Component;

/// <summary>
/// Tests reading the central package versions that a packed consumer project uses.
/// </summary>
[Trait(TestTraitNames.CapabilityName, TestTraits.VersioningCapability)]
public static class CentralPackageVersionsTests
{
    private const string Central = """
        <Project>
          <ItemGroup>
            <PackageVersion Include="Microsoft.Extensions.Options" Version="10.0.15" />
            <PackageVersion Include="Npgsql" Version="10.0.3" />
          </ItemGroup>
          <ItemGroup Condition="'$(TargetFramework)' == 'net11.0'">
            <PackageVersion Update="Microsoft.Extensions.Options" Version="11.0.0" />
          </ItemGroup>
        </Project>
        """;

    private const string Selected = """
        <Project>
          <ItemGroup>
            <PackageVersion Include="Microsoft.CodeAnalysis.CSharp" Version="5.12.0" Condition="'$(UseOlderRoslyn)' != 'true'" />
            <PackageVersion Include="Microsoft.CodeAnalysis.CSharp" Version="5.9.0" Condition=" '$(UseOlderRoslyn)'=='true' " />
            <PackageVersion Include="xunit.v3.assert" Version="4.0.0" Condition="'$(UseOlderRoslyn)' == 'true'" />
          </ItemGroup>
        </Project>
        """;

    [Fact]
    public static void Read_uses_the_included_versions_for_a_framework_without_a_group()
    {
        // Act
        var versions = CentralPackageVersions.Read(XDocument.Parse(Central), ConsumerProjectDocument.WithProperties("<TargetFramework>net10.0</TargetFramework>"));

        // Assert
        versions["Microsoft.Extensions.Options"].ShouldBe("10.0.15");
        versions["Npgsql"].ShouldBe("10.0.3");
        versions.Count.ShouldBe(2);
    }

    [Fact]
    public static void Read_applies_the_updates_of_the_matching_framework_group()
    {
        // Act
        var versions = CentralPackageVersions.Read(XDocument.Parse(Central), ConsumerProjectDocument.WithProperties("<TargetFramework>net11.0</TargetFramework>"));

        // Assert
        versions["Microsoft.Extensions.Options"].ShouldBe("11.0.0");
        versions["Npgsql"].ShouldBe("10.0.3");
    }

    [Fact]
    public static void Read_uses_the_default_items_of_a_selector_property_that_the_consumer_project_does_not_set()
    {
        // Act
        var versions = CentralPackageVersions.Read(XDocument.Parse(Selected), ConsumerProjectDocument.WithProperties("<TargetFramework>net11.0</TargetFramework>"));

        // Assert
        versions["Microsoft.CodeAnalysis.CSharp"].ShouldBe("5.12.0", "an unset property is empty, so only the != 'true' item applies.");
        versions.ContainsKey("xunit.v3.assert").ShouldBeFalse("an item that needs the property set does not apply to a project that leaves it unset.");
    }

    [Fact]
    public static void Read_uses_the_selected_items_of_a_selector_property_that_the_consumer_project_sets()
    {
        // Act
        var versions = CentralPackageVersions.Read(
            XDocument.Parse(Selected), ConsumerProjectDocument.WithProperties("<TargetFramework>net11.0</TargetFramework><UseOlderRoslyn>True</UseOlderRoslyn>"));

        // Assert
        versions["Microsoft.CodeAnalysis.CSharp"].ShouldBe("5.9.0", "MSBuild compares the property value case-insensitively.");
        versions["xunit.v3.assert"].ShouldBe("4.0.0");
    }

    [Theory]
    [InlineData("Exists('custom.props')")]
    [InlineData("'$(UseOlderRoslyn)' == 'true' And '$(TargetFramework)' == 'net11.0'")]
    [InlineData("'$(UseOlderRoslyn)' == '$(Other)'")]
    [InlineData("'$(UseOlderRoslyn.Trim())' == 'true'")]
    [InlineData("'%(Identity)' == 'true'")]
    [InlineData("$(UseOlderRoslyn) == true")]
    [InlineData("'true' == '$(UseOlderRoslyn)'")]
    [InlineData("'$(UseOlderRoslyn)' == 'tr%75e'")]
    public static void Read_rejects_a_condition_it_cannot_evaluate(string condition)
    {
        // Arrange
        var document = new XDocument(new XElement("Project", new XElement("ItemGroup", new XAttribute("Condition", condition),
            new XElement("PackageVersion", new XAttribute("Include", "Npgsql"), new XAttribute("Version", "10.0.3")))));

        // Act
        Action act = () => CentralPackageVersions.Read(document, ConsumerProjectDocument.WithProperties("<TargetFramework>net11.0</TargetFramework>"));

        // Assert
        act.ShouldThrow<InvalidOperationException>().Message.ShouldBe(
            "Directory.Packages.props has a PackageVersion condition that is not one '$(Property)' == 'value' or '$(Property)' != 'value' comparison: "
            + condition);
    }

    [Theory]
    [InlineData("<PropertyGroup><UseOlderRoslyn Condition=\"'$(Configuration)' == 'Release'\">true</UseOlderRoslyn></PropertyGroup>")]
    [InlineData("<PropertyGroup Condition=\"'$(Configuration)' == 'Release'\"><UseOlderRoslyn>true</UseOlderRoslyn></PropertyGroup>")]
    [InlineData("<PropertyGroup><UseOlderRoslyn>$(Other)</UseOlderRoslyn></PropertyGroup>")]
    [InlineData("<Target Name=\"Select\"><PropertyGroup><UseOlderRoslyn>true</UseOlderRoslyn></PropertyGroup></Target>")]
    public static void Read_rejects_a_condition_on_a_property_whose_value_the_consumer_project_does_not_state(string properties)
    {
        // Arrange
        var project = XDocument.Parse("<Project>" + properties + "</Project>");

        // Act
        Action act = () => CentralPackageVersions.Read(XDocument.Parse(Selected), project);

        // Assert
        act.ShouldThrow<InvalidOperationException>().Message.ShouldBe(
            "Directory.Packages.props has a PackageVersion condition on UseOlderRoslyn, which the consumer project sets conditionally, in a target, "
            + "or from another value: '$(UseOlderRoslyn)' != 'true'");
    }

    [Fact]
    public static void Read_rejects_a_package_that_two_applying_items_include()
    {
        // Arrange
        var document = XDocument.Parse("""
            <Project>
              <ItemGroup>
                <PackageVersion Include="Npgsql" Version="10.0.3" />
                <PackageVersion Include="Npgsql" Version="11.0.0" Condition="'$(UseNewNpgsql)' != 'true'" />
              </ItemGroup>
            </Project>
            """);

        // Act
        Action act = () => CentralPackageVersions.Read(document, ConsumerProjectDocument.WithProperties("<TargetFramework>net11.0</TargetFramework>"));

        // Assert
        act.ShouldThrow<InvalidOperationException>().Message.ShouldBe("Directory.Packages.props includes Npgsql more than once for the consumer project.");
    }

    [Fact]
    public static void Read_rejects_an_update_of_a_package_that_no_item_includes()
    {
        // Arrange
        var document = XDocument.Parse("""
            <Project>
              <ItemGroup Condition="'$(TargetFramework)' == 'net11.0'">
                <PackageVersion Update="Npgsql" Version="11.0.0" />
              </ItemGroup>
            </Project>
            """);

        // Act
        Action act = () => CentralPackageVersions.Read(document, ConsumerProjectDocument.WithProperties("<TargetFramework>net11.0</TargetFramework>"));

        // Assert
        act.ShouldThrow<InvalidOperationException>().Message.ShouldBe("Directory.Packages.props updates Npgsql, which no PackageVersion includes.");
    }

    [Theory]
    [InlineData("samples/Results/BasicResults.Sample/BasicResults.Sample.csproj")]
    [InlineData("samples/Mediator/Mediator.Sample/Mediator.Sample.csproj")]
    [InlineData("samples/HttpRequests/HttpRequests.Sample/HttpRequests.Sample.csproj")]
    [InlineData("samples/PackagedQuality/PackagedQuality.Sample/PackagedQuality.Sample.csproj")]
    public static void Read_gives_each_consumed_sample_the_default_items_of_the_repository_selector_properties(string sample)
    {
        // Arrange
        var root = RepositoryRoot.Locate("SharedKernel.slnx");
        var central = XDocument.Load(Path.Combine(root, "Directory.Packages.props"));
        var project = XDocument.Load(Path.Combine(root, sample));
        PackageConsumption.AddConsumerProperties(project, TestTargetFramework.Moniker);
        var defaults = central.Descendants("PackageVersion")
            .Where(static item => ((string?)item.Attribute("Condition"))?.Contains("!=", StringComparison.Ordinal) == true)
            .ToDictionary(static item => (string)item.Attribute("Include")!, static item => (string)item.Attribute("Version")!, StringComparer.Ordinal);

        // Act
        var versions = CentralPackageVersions.Read(central, project);

        // Assert
        defaults.ShouldNotBeEmpty("the repository selects versions through properties that the samples do not set.");
        foreach (var (package, version) in defaults)
        {
            versions[package].ShouldBe(version, $"{sample} sets no selector property, so {package} keeps its default version.");
        }
    }
}
