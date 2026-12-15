using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;

namespace SharedKernel.Aspire.Hosting.Tests.Component;

/// <summary>Tests the release image publishing of a .NET project: it applies only to a publish with a configured tag.</summary>
public sealed class DotnetProjectReleasePublishingTests
{
    [Fact]
    public async Task A_publish_with_a_tag_builds_a_tagged_image_and_passes_the_version_and_revision()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder(
        [
            "--operation", "publish",
            "--ASPIRE_CONTAINER_IMAGE_TAG=1.2.3",
            "--ASPIRE_CONTAINER_REGISTRY=registry.example",
            "--ASPIRE_DEPLOYMENT_VERSION=1.2.3",
            "--ASPIRE_SOURCE_REVISION=abc123",
        ]);
        var api = builder.AddDotnetProject("api", StartupProject.Path);

        // Act
        api.WithReleasePublishing();
        var variables = await EnvironmentVariables.Of(api.Resource);

        // Assert
        variables["DEPLOYMENT_VERSION"].ShouldBe("1.2.3");
        variables["SOURCE_REVISION"].ShouldBe("abc123");
        var image = api.Resource.Annotations.OfType<ContainerImageAnnotation>().ShouldHaveSingleItem();
        image.Tag.ShouldBe("1.2.3");
        image.Registry.ShouldBe("registry.example");
    }

    [Fact]
    public async Task The_configuration_keys_and_variables_are_the_ones_the_host_names()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder(["--operation", "publish", "--APP_TAG=7", "--APP_REVISION=def456"]);
        var api = builder.AddDotnetProject("api", StartupProject.Path);

        // Act
        api.WithReleasePublishing(options =>
        {
            options.ImageTagKey = "APP_TAG";
            options.SourceRevisionKey = "APP_REVISION";
            options.SourceRevisionVariable = "APP_SOURCE_REVISION";
        });
        var variables = await EnvironmentVariables.Of(api.Resource);

        // Assert
        variables["APP_SOURCE_REVISION"].ShouldBe("def456");
        variables.Keys.ShouldNotContain("DEPLOYMENT_VERSION");
        api.Resource.Annotations.OfType<ContainerImageAnnotation>().ShouldHaveSingleItem().Tag.ShouldBe("7");
    }

    [Fact]
    public void Without_a_tag_and_in_run_mode_the_project_is_left_alone()
    {
        // Arrange
        var publishingWithoutTag = DistributedApplication.CreateBuilder(["--operation", "publish"]);
        var running = DistributedApplication.CreateBuilder(["--ASPIRE_CONTAINER_IMAGE_TAG=1.2.3"]);
        var first = publishingWithoutTag.AddDotnetProject("api", StartupProject.Path);
        var second = running.AddDotnetProject("api", StartupProject.Path);

        // Act
        first.WithReleasePublishing();
        second.WithReleasePublishing();

        // Assert
        first.Resource.Annotations.OfType<ContainerImageAnnotation>().ShouldBeEmpty();
        second.Resource.Annotations.OfType<ContainerImageAnnotation>().ShouldBeEmpty();
    }

    [Fact]
    public void A_blank_key_is_refused()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);
        var api = builder.AddDotnetProject("api", StartupProject.Path);

        // Act
        var configure = () => api.WithReleasePublishing(options => options.ImageTagKey = " ");

        // Assert
        configure.ShouldThrow<ArgumentException>();
    }
}
