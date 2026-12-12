using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Microsoft.Extensions.Logging.Abstractions;

namespace SharedKernel.Aspire.Hosting.Tests.Component;

/// <summary>Tests the SeaweedFS S3 container resource builder: image, endpoints, credentials, data storage, host port, filer UI and argument validation.</summary>
public sealed class SeaweedFsResourceTests
{
    private const string DataFolder = "/data";

    [Fact]
    public async Task AddSeaweedFs_adds_a_private_container_with_a_pinned_image_health_checks_and_a_safe_admin_port()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);

        // Act
        var seaweedFs = builder.AddSeaweedFs("seaweed", "media");
        var configuration = await ExecutionConfigurationBuilder
            .Create(seaweedFs.Resource)
            .WithArgumentsConfig()
            .BuildAsync(
                new DistributedApplicationExecutionContext(DistributedApplicationOperation.Run),
                NullLogger.Instance,
                TestContext.Current.CancellationToken);

        // Assert
        var image = seaweedFs.Resource.Annotations.OfType<ContainerImageAnnotation>().ShouldHaveSingleItem();
        var endpoints = seaweedFs.Resource.Annotations.OfType<EndpointAnnotation>().ToArray();
        image.Registry.ShouldBe("docker.io");
        image.Image.ShouldBe("chrislusf/seaweedfs");
        image.SHA256.ShouldBe("c7d6c721b30ae711db766bbbfd40192776e263d4e51e22f57baef7bef93c12c6");
        endpoints.ShouldHaveCount(2);
        endpoints.ShouldAllSatisfy(endpoint => endpoint.IsExternal.ShouldBeFalse());
        endpoints.ShouldContain(endpoint => endpoint.Name == SeaweedFsResource.S3EndpointName && endpoint.TargetPort == 8333);
        endpoints.ShouldContain(endpoint => endpoint.Name == "master" && endpoint.TargetPort == 9333);
        seaweedFs.Resource.Annotations.OfType<HealthCheckAnnotation>().Select(check => check.Key).Order().ToArray().ShouldBe(
            ["seaweed_master_/cluster/healthz_200_check", "seaweed_s3_/healthz_200_check"]);
        seaweedFs.Resource.Annotations.OfType<ContainerLifetimeAnnotation>().ShouldBeEmpty();
        seaweedFs.Resource.PrimaryEndpoint.EndpointName.ShouldBe(SeaweedFsResource.S3EndpointName);
        configuration.ArgumentsWithUnprocessed.Select(argument => argument.Processed)
            .ShouldContain("-admin.port=12646", "the internal admin worker gRPC port must stay below Linux's default ephemeral range");
    }

    [Fact]
    public async Task AddSeaweedFs_passes_the_credentials_and_the_default_bucket_to_the_container()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);

        // Act
        var seaweedFs = builder.AddSeaweedFs("seaweed", "media");
        var variables = await EnvironmentVariables.Of(seaweedFs.Resource);

        // Assert
        seaweedFs.Resource.AccessKeyParameter.Name.ShouldBe("seaweed-access-key");
        seaweedFs.Resource.SecretKeyParameter.Name.ShouldBe("seaweed-secret-key");
        seaweedFs.Resource.BucketParameter.Name.ShouldBe("seaweed-bucket");
        variables["S3_BUCKET"].ShouldBe("media");
        variables.ContainsKey("AWS_ACCESS_KEY_ID").ShouldBeTrue();
        variables.ContainsKey("AWS_SECRET_ACCESS_KEY").ShouldBeTrue();
    }

    [Fact]
    public void AddSeaweedFs_mounts_no_volume()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);

        // Act
        var seaweedFs = builder.AddSeaweedFs("seaweed", "media");

        // Assert
        seaweedFs.Resource.Annotations.OfType<ContainerMountAnnotation>().ShouldBeEmpty();
    }

    [Fact]
    public void WithDataVolume_mounts_a_generated_named_volume_at_the_data_folder()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);
        var seaweedFs = builder.AddSeaweedFs("seaweed", "media");

        // Act
        seaweedFs.WithDataVolume();

        // Assert
        var volume = seaweedFs.Resource.Annotations.OfType<ContainerMountAnnotation>().ShouldHaveSingleItem();
        volume.Source.ShouldBe(VolumeNameGenerator.Generate(seaweedFs, "data"));
        volume.Target.ShouldBe(DataFolder);
        volume.Type.ShouldBe(ContainerMountType.Volume);
        volume.IsReadOnly.ShouldBeFalse();
    }

    [Fact]
    public void WithDataVolume_uses_the_given_name_and_read_only_flag()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);
        var seaweedFs = builder.AddSeaweedFs("seaweed", "media");

        // Act
        seaweedFs.WithDataVolume("seaweedfs-data", isReadOnly: true);

        // Assert
        var volume = seaweedFs.Resource.Annotations.OfType<ContainerMountAnnotation>().ShouldHaveSingleItem();
        volume.Source.ShouldBe("seaweedfs-data");
        volume.IsReadOnly.ShouldBeTrue();
    }

    [Fact]
    public void WithDataBindMount_mounts_the_source_at_the_data_folder()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);
        var seaweedFs = builder.AddSeaweedFs("seaweed", "media");
        var source = Path.Combine(Path.GetTempPath(), "seaweedfs-data");

        // Act
        seaweedFs.WithDataBindMount(source);

        // Assert
        var mount = seaweedFs.Resource.Annotations.OfType<ContainerMountAnnotation>().ShouldHaveSingleItem();
        mount.Source.ShouldBe(source);
        mount.Target.ShouldBe(DataFolder);
        mount.Type.ShouldBe(ContainerMountType.BindMount);
    }

    [Fact]
    public void WithHostPort_sets_the_host_port_of_the_s3_endpoint()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);
        var seaweedFs = builder.AddSeaweedFs("seaweed", "media");

        // Act
        seaweedFs.WithHostPort(18333);

        // Assert
        var s3 = seaweedFs.Resource.Annotations.OfType<EndpointAnnotation>().ShouldHaveSingleItem(endpoint => endpoint.Name == SeaweedFsResource.S3EndpointName);
        s3.Port.ShouldBe(18333);
    }

    [Fact]
    public void WithFilerUi_exposes_the_filer_endpoint_in_run_mode()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);
        var seaweedFs = builder.AddSeaweedFs("seaweed", "media");

        // Act
        seaweedFs.WithFilerUi();

        // Assert
        var filer = seaweedFs.Resource.Annotations.OfType<EndpointAnnotation>().ShouldHaveSingleItem(endpoint => endpoint.Name == SeaweedFsResource.FilerUiEndpointName);
        filer.TargetPort.ShouldBe(8888);
        filer.IsExternal.ShouldBeTrue();
        filer.UriScheme.ShouldBe("http");
    }

    [Fact]
    public void WithFilerUi_adds_no_endpoint_when_publishing()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder(new DistributedApplicationOptions { Args = ["--publisher", "manifest", "--output-path", "manifest.json"] });
        var seaweedFs = builder.AddSeaweedFs("seaweed", "media");

        // Act
        seaweedFs.WithFilerUi();

        // Assert
        seaweedFs.Resource.Annotations.OfType<EndpointAnnotation>().ShouldNotContain(endpoint => endpoint.Name == SeaweedFsResource.FilerUiEndpointName);
    }

    [Fact]
    public void AddSeaweedFs_exposes_no_filer_endpoint_by_default()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);

        // Act
        var seaweedFs = builder.AddSeaweedFs("seaweed", "media");

        // Assert
        seaweedFs.Resource.Annotations.OfType<EndpointAnnotation>().ShouldNotContain(endpoint => endpoint.Name == SeaweedFsResource.FilerUiEndpointName);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void WithDataBindMount_rejects_a_blank_source(string source)
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);
        var seaweedFs = builder.AddSeaweedFs("seaweed", "media");

        // Act
        var action = () => seaweedFs.WithDataBindMount(source);

        // Assert
        action.ShouldThrow<ArgumentException>().ParamName.ShouldBe("source");
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void AddSeaweedFs_rejects_a_blank_default_bucket(string bucketDefault)
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);

        // Act
        var action = () => builder.AddSeaweedFs("seaweed", bucketDefault);

        // Assert
        action.ShouldThrow<ArgumentException>().ParamName.ShouldBe("bucketDefault");
    }

    [Fact]
    public void AddSeaweedFs_rejects_a_null_default_bucket()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);

        // Act
        var action = () => builder.AddSeaweedFs("seaweed", null!);

        // Assert
        action.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("bucketDefault");
    }

    [Fact]
    public async Task WithAccessKey_replaces_the_generated_credentials_with_the_given_parameters()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);
        var accessKey = builder.AddParameter("custom-access", "custom-access-value", secret: true);
        var secretKey = builder.AddParameter("custom-secret", "custom-secret-value", secret: true);
        var seaweedFs = builder.AddSeaweedFs("seaweed", "media");

        // Act
        seaweedFs.WithAccessKey(accessKey).WithSecretKey(secretKey);
        var variables = await EnvironmentVariables.Of(seaweedFs.Resource);

        // Assert
        seaweedFs.Resource.AccessKeyParameter.ShouldBeSameAs(accessKey.Resource);
        seaweedFs.Resource.SecretKeyParameter.ShouldBeSameAs(secretKey.Resource);
        variables["AWS_ACCESS_KEY_ID"].ShouldBe("custom-access-value");
        variables["AWS_SECRET_ACCESS_KEY"].ShouldBe("custom-secret-value");
    }

    [Fact]
    public async Task AddBucket_adds_a_child_resource_and_provisions_every_bucket_at_startup()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);
        var seaweedFs = builder.AddSeaweedFs("seaweed", "media");

        // Act
        var thumbnails = seaweedFs.AddBucket("thumbnails");
        var exports = seaweedFs.AddBucket("exports", "export-files");
        var variables = await EnvironmentVariables.Of(seaweedFs.Resource);

        // Assert
        thumbnails.Resource.Parent.ShouldBeSameAs(seaweedFs.Resource);
        thumbnails.Resource.BucketName.ShouldBe("thumbnails");
        exports.Resource.Name.ShouldBe("exports");
        exports.Resource.BucketName.ShouldBe("export-files");
        variables["S3_BUCKET"].ShouldBe("media,thumbnails,export-files");
    }

    [Theory]
    [InlineData("a,b")]
    [InlineData("a b")]
    [InlineData("a\u00A0b")]
    [InlineData("a\u2003b")]
    public void AddBucket_rejects_a_bucket_name_that_would_break_the_comma_separated_list(string bucketName)
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);
        var seaweedFs = builder.AddSeaweedFs("seaweed", "media");

        // Act
        var action = () => seaweedFs.AddBucket("thumbnails", bucketName);

        // Assert
        action.ShouldThrow<ArgumentException>().ParamName.ShouldBe("bucketName");
    }
}
