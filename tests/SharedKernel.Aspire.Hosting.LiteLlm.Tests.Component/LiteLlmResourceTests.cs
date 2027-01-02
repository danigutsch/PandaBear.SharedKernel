#pragma warning disable ASPIRECERTIFICATES001 // Aspire marks its certificate API as experimental.
using System.Text.Json;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Microsoft.Extensions.DependencyInjection;

namespace SharedKernel.Aspire.Hosting.LiteLlm.Tests.Component;

/// <summary>Tests the LiteLLM gateway: image, key, models, HTTPS, and that it contacts nobody but its models.</summary>
public sealed class LiteLlmResourceTests
{
    [Fact]
    public void The_gateway_is_a_pinned_container_that_is_ready_when_it_answers()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);

        // Act
        var gateway = builder.AddLiteLlm("gateway");

        // Assert
        var image = gateway.Resource.Annotations.OfType<ContainerImageAnnotation>().ShouldHaveSingleItem();
        image.Registry.ShouldBe("ghcr.io");
        image.Image.ShouldBe("berriai/litellm");
        image.SHA256.ShouldNotBeNull().ShouldMatch("^[0-9a-f]{64}$");
        var endpoint = gateway.Resource.Annotations.OfType<EndpointAnnotation>().ShouldHaveSingleItem();
        endpoint.Name.ShouldBe("http");
        endpoint.TargetPort.ShouldBe(4000);
        endpoint.IsExternal.ShouldBeFalse();
        gateway.Resource.Annotations.OfType<HealthCheckAnnotation>().ShouldHaveSingleItem();
        gateway.Resource.Annotations.OfType<ContainerMountAnnotation>().ShouldBeEmpty();
    }

    [Fact]
    public async Task Every_request_needs_the_secret_key_and_nothing_else_is_contacted()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);
        var key = builder.AddParameter("gateway-key", "example", secret: true);
        var gateway = builder.AddLiteLlm("gateway", key);

        // Act
        var variables = await AppHostModel.EvaluateEnvironment(gateway.Resource, builder.ExecutionContext, TestContext.Current.CancellationToken);

        // Assert
        gateway.Resource.KeyExpression.Format.ShouldBe("sk-{0}");
        gateway.Resource.KeyExpression.ValueProviders.ShouldHaveSingleItem().ShouldBeSameAs(key.Resource);
        variables["LITELLM_MASTER_KEY"].ShouldBeSameAs(gateway.Resource.KeyExpression);
        variables["LITELLM_TELEMETRY_DISABLED"].ShouldBe("true");
        variables["LITELLM_LOCAL_MODEL_COST_MAP"].ShouldBe("True");
        variables["LITELLM_LOCAL_ANTHROPIC_BETA_HEADERS"].ShouldBe("True");
        variables["LITELLM_LOCAL_AUTOROUTER_PRESETS"].ShouldBe("True");
        variables["LITELLM_LOCAL_BLOG_POSTS"].ShouldBe("True");
    }

    [Fact]
    public void A_key_is_generated_when_none_is_given()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);

        // Act
        var gateway = builder.AddLiteLlm("gateway");

        // Assert
        var key = gateway.Resource.KeyExpression.ValueProviders.ShouldHaveSingleItem().ShouldBeOfType<ParameterResource>();
        key.Name.ShouldBe("gateway-key");
        key.Secret.ShouldBeTrue();
    }

    [Fact]
    public async Task Models_are_in_the_configuration_and_their_keys_are_not()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);
        var key = builder.AddParameter("first-key", "example-value", secret: true);
        var gateway = builder.AddLiteLlm("gateway")
            .WithModel("large", ReferenceExpression.Create($"https://first.example/v1"), "vendor/large", key)
            .WithModel("small", ReferenceExpression.Create($"https://second.example/v1"));

        // Act
        var (text, arguments) = await LiteLlmConfiguration.Read(gateway.Resource);
        var variables = await AppHostModel.EvaluateEnvironment(gateway.Resource, builder.ExecutionContext, TestContext.Current.CancellationToken);

        // Assert
        arguments.ShouldBe(["--config", "/etc/litellm/config.json"]);
        text.ShouldNotContain("example-value", StringComparison.Ordinal);
        using var document = JsonDocument.Parse(text);
        document.RootElement.GetProperty("general_settings").GetProperty("master_key").GetString().ShouldBe("os.environ/LITELLM_MASTER_KEY");
        var models = document.RootElement.GetProperty("model_list").EnumerateArray().ToArray();
        models.Select(static model => model.GetProperty("model_name").GetString()).ToArray().ShouldBe(["large", "small"]);
        models.Select(static model => model.GetProperty("litellm_params").GetProperty("model").GetString()).ToArray().ShouldBe(["openai/vendor/large", "openai/small"]);
        models[1].GetProperty("litellm_params").GetProperty("api_base").GetString().ShouldBe("os.environ/MODEL_2_ADDRESS");
        models[1].GetProperty("litellm_params").GetProperty("api_key").GetString().ShouldBe("none");
        models[0].GetProperty("litellm_params").GetProperty("api_key").GetString().ShouldBe("os.environ/MODEL_1_KEY");
        models[0].GetProperty("model_info").GetProperty("supported_endpoints")[0].GetString().ShouldBe("/v1/responses");
        variables["MODEL_1_KEY"].ShouldBeSameAs(key.Resource);
        variables["MODEL_2_ADDRESS"].ShouldBeOfType<ReferenceExpression>().Format.ShouldBe("https://second.example/v1");
        variables.ContainsKey("MODEL_2_KEY").ShouldBeFalse();
    }

    [Fact]
    public void A_name_cannot_stand_for_two_models()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);
        var address = ReferenceExpression.Create($"https://first.example/v1");
        var gateway = builder.AddLiteLlm("gateway").WithModel("large", address);

        // Act
        Action add = () => gateway.WithModel("large", address);

        // Assert
        add.ShouldThrow<ArgumentException>().Message.ShouldContain("large", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true, "https")]
    [InlineData(false, "http")]
    public async Task A_local_run_serves_https_when_the_machine_has_a_trusted_certificate(bool trusted, string scheme)
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);
        builder.Services.AddSingleton<IDeveloperCertificateService>(new TestDeveloperCertificates(trusted));
        var gateway = builder.AddLiteLlm("gateway");

        // Act
        await using var run = await AppHostRun.Start(builder, TestContext.Current.CancellationToken);

        // Assert
        gateway.Resource.Annotations.OfType<EndpointAnnotation>().ShouldHaveSingleItem().UriScheme.ShouldBe(scheme);
    }

    [Fact]
    public async Task The_server_reads_the_certificate_and_key_that_aspire_places_in_the_container()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);
        var gateway = builder.AddLiteLlm("gateway");

        // Act
        var variables = await HttpsCertificateModel.EvaluateEnvironment(gateway.Resource, password: null, TestContext.Current.CancellationToken);

        // Assert
        variables["SSL_CERTFILE_PATH"].ShouldBeOfType<ReferenceExpression>().Format.ShouldBe("/certs/example.crt");
        variables["SSL_KEYFILE_PATH"].ShouldBeOfType<ReferenceExpression>().Format.ShouldBe("/certs/example.key");
    }

    [Fact]
    public async Task A_key_with_a_password_is_refused_because_the_server_cannot_open_it()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);
        var gateway = builder.AddLiteLlm("gateway");
        var password = builder.AddParameter("key-password", "example", secret: true);

        // Act
        var error = await ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>(async () => await HttpsCertificateModel.EvaluateEnvironment(gateway.Resource, password.Resource, TestContext.Current.CancellationToken));

        // Assert
        error.Message.ShouldContain("gateway", StringComparison.Ordinal);
        error.Message.ShouldContain("password", StringComparison.Ordinal);
    }
}
