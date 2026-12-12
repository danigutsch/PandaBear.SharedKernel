using System.Xml.Linq;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Hosting;
using SharedKernel.Testing;
using Xunit;

namespace SharedKernel.OpenApi.Tests.Component;

/// <summary>
/// Verifies trusted build-time OpenAPI generation detection.
/// </summary>
public sealed class OpenApiGenerationModeTests
{
    [Fact]
    public void Requires_the_generation_environment_and_document_generator_identity()
    {
        // Arrange
        var generationBuilder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = OpenApiGenerationMode.HostEnvironmentName
        });
        var normalBuilder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = Environments.Production
        });

        // Act
        var trustedGeneration = OpenApiGenerationMode.IsEnabled(generationBuilder.Environment, "GetDocument.Insider");
        var ordinaryApplication = OpenApiGenerationMode.IsEnabled(generationBuilder.Environment, "ExampleApplication.Admin.ApiService");
        var missingEnvironment = OpenApiGenerationMode.IsEnabled(normalBuilder.Environment, "GetDocument.Insider");

        // Assert
        trustedGeneration.ShouldBeTrue();
        ordinaryApplication.ShouldBeFalse();
        missingEnvironment.ShouldBeFalse();
    }

    [Fact]
    public void Does_not_enable_generation_for_the_current_test_process()
    {
        // Arrange
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = OpenApiGenerationMode.HostEnvironmentName
        });

        // Act
        var isEnabled = OpenApiGenerationMode.IsEnabled(builder.Environment);

        // Assert
        isEnabled.ShouldBeFalse();
    }

    [Fact]
    public void The_package_selects_the_generation_environment_for_build_time_document_generation_unless_the_project_does()
    {
        // Arrange
        var project = Path.Combine(RepositoryRoot.Locate("SharedKernel.slnx"), "src", "SharedKernel", "SharedKernel.OpenApi");
        var packedProps = XDocument.Load(Path.Combine(project, "SharedKernel.OpenApi.csproj")).Descendants("None").ShouldHaveSingleItem(
            static item => item.Attribute("PackagePath")?.Value == "buildTransitive/PandaBear.SharedKernel.OpenApi.props"
                && item.Attribute("Pack")?.Value == "true");
        var propsPath = Path.Combine(project, packedProps.Attribute("Include").ShouldNotBeNull().Value);

        // Act
        var property = XDocument.Load(propsPath).Descendants("OpenApiGenerationEnvironment").ShouldHaveSingleItem();

        // Assert
        property.Value.ShouldBe(OpenApiGenerationMode.HostEnvironmentName, "the document generator runs in the environment that generation mode recognizes");
        var condition = property.Attribute("Condition").ShouldNotBeNull().Value;
        condition.ShouldBe("'$(OpenApiGenerationEnvironment)' == ''", "a project that sets the property keeps its own value");
    }
}
