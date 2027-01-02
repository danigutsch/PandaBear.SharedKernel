using System.Runtime.Versioning;
using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using SharedKernel.Testing;

namespace SharedKernel.Aspire.Hosting.K6.Tests.Component;

/// <summary>Tests the K6 scenario resource builder: image pinning, mounts, arguments, log-file preparation, client credentials and the bundled library scripts.</summary>
public sealed class K6ScenarioResourceExtensionsTests : IDisposable
{
    private readonly TemporaryDirectory temporaryDirectory = new();

    private string DirectoryPath => temporaryDirectory.Path;

    /// <inheritdoc />
    public void Dispose() => temporaryDirectory.Dispose();

    [Fact]
    public void AddK6Scenario_pins_the_image_by_tag_and_digest()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);

        // Act
        var k6 = builder.AddK6Scenario("smoke", DirectoryPath, "scenarios/smoke.js", Path.Combine(DirectoryPath, "results"));

        // Assert
        var image = k6.Resource.Annotations.OfType<ContainerImageAnnotation>().ShouldHaveSingleItem();
        image.Image.ShouldBe("grafana/k6");
        image.SHA256.ShouldBe("8cd78f9d0de5f50bc8821cceecf356d5d9e839e6611c226a3fcf13c591080fbd");
    }

    [Fact]
    public void AddK6Scenario_starts_only_on_request()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);

        // Act
        var k6 = builder.AddK6Scenario("smoke", DirectoryPath, "scenarios/smoke.js", Path.Combine(DirectoryPath, "results"));

        // Assert
        k6.Resource.Annotations.OfType<ExplicitStartupAnnotation>().Count().ShouldBe(1);
    }

    [Fact]
    public void AddK6Scenario_mounts_scripts_and_library_read_only_and_results_writable()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);
        var results = Path.Combine(DirectoryPath, "results");

        // Act
        var k6 = builder.AddK6Scenario("smoke", DirectoryPath, "scenarios/smoke.js", results);

        // Assert
        var mounts = k6.Resource.Annotations.OfType<ContainerMountAnnotation>().ToDictionary(mount => mount.Target);
        mounts["/scripts"].Source.ShouldBe(DirectoryPath);
        mounts["/scripts"].IsReadOnly.ShouldBeTrue();
        mounts["/k6lib"].IsReadOnly.ShouldBeTrue();
        File.Exists(Path.Combine(mounts["/k6lib"].Source!, "auth.js")).ShouldBeTrue();
        File.Exists(Path.Combine(mounts["/k6lib"].Source!, "summary.js")).ShouldBeTrue();
        File.Exists(Path.Combine(mounts["/k6lib"].Source!, "profiles.js")).ShouldBeTrue();
        mounts["/results"].Source.ShouldBe(results);
        mounts["/results"].IsReadOnly.ShouldBeFalse();
        Directory.Exists(results).ShouldBeTrue();
    }

    [Fact]
    public void AddK6Scenario_materializes_the_library_under_the_per_user_data_folder()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);

        // Act
        var k6 = builder.AddK6Scenario("smoke", DirectoryPath, "scenarios/smoke.js", Path.Combine(DirectoryPath, "results"));

        // Assert
        var library = k6.Resource.Annotations.OfType<ContainerMountAnnotation>().Where(mount => mount.Target == "/k6lib").ShouldHaveSingleItem();
        library.Source.ShouldStartWith(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), StringComparison.Ordinal);
    }

    [UnixFact]
    public void AddK6Scenario_replaces_a_linked_library_file_without_writing_through_the_link()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);
        var first = builder.AddK6Scenario("smoke", DirectoryPath, "scenarios/smoke.js", Path.Combine(DirectoryPath, "results"));
        var library = first.Resource.Annotations.OfType<ContainerMountAnnotation>().Where(mount => mount.Target == "/k6lib").ShouldHaveSingleItem().Source!;
        var decoy = Path.Combine(DirectoryPath, "decoy.txt");
        File.WriteAllText(decoy, "decoy");
        var authPath = Path.Combine(library, "auth.js");
        File.Delete(authPath);
        File.CreateSymbolicLink(authPath, decoy);

        // Act
        DistributedApplication.CreateBuilder([]).AddK6Scenario("smoke", DirectoryPath, "scenarios/smoke.js", Path.Combine(DirectoryPath, "results"));

        // Assert
        File.ReadAllText(decoy).ShouldBe("decoy");
        new FileInfo(authPath).LinkTarget.ShouldBeNull();
        File.ReadAllText(authPath).ShouldContain("getAccessToken", StringComparison.Ordinal);
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public void AddK6Scenario_makes_only_a_results_directory_it_created_shared_with_the_sticky_bit()
    {
        // Arrange
        var created = Path.Combine(DirectoryPath, "created");
        var existing = Directory.CreateDirectory(Path.Combine(DirectoryPath, "existing")).FullName;
        File.SetUnixFileMode(existing, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

        // Act
        DistributedApplication.CreateBuilder([]).AddK6Scenario("created", DirectoryPath, "scenarios/smoke.js", created);
        DistributedApplication.CreateBuilder([]).AddK6Scenario("existing", DirectoryPath, "scenarios/smoke.js", existing);

        // Assert
        var shared = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
            | UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute
            | UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute | UnixFileMode.StickyBit;
        File.GetUnixFileMode(created).ShouldBe(shared);
        File.GetUnixFileMode(existing).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    }

    [Fact]
    public async Task AddK6Scenario_runs_the_script_from_the_scripts_mount()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);

        // Act
        var k6 = builder.AddK6Scenario("smoke", DirectoryPath, "scenarios/smoke.js", Path.Combine(DirectoryPath, "results"));

        // Assert
        var arguments = await AppHostModel.EvaluateArguments(k6.Resource, TestContext.Current.CancellationToken);
        arguments[0].ShouldBe("run");
        arguments.ShouldContain("/scripts/scenarios/smoke.js");
        arguments.ShouldNotContain("--vus");
        arguments.ShouldNotContain("--duration");
    }

    [Fact]
    public async Task AddK6Scenario_writes_the_k6_log_and_console_output_to_files_in_the_results_mount()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);

        // Act
        var k6 = builder.AddK6Scenario("smoke", DirectoryPath, "scenarios/smoke.js", Path.Combine(DirectoryPath, "results"));

        // Assert
        var arguments = await AppHostModel.EvaluateArguments(k6.Resource, TestContext.Current.CancellationToken);
        arguments.ShouldContain("--log-output=file=/results/k6.log");
        arguments.ShouldContain("--console-output=/results/k6-console.log");
        arguments.ShouldContain("/scripts/scenarios/smoke.js");
        k6.Resource.Annotations.OfType<ContainerRuntimeArgsCallbackAnnotation>().ShouldBeEmpty();
    }

    [UnixFact]
    [UnsupportedOSPlatform("windows")]
    public void AddK6Scenario_prepares_empty_log_files_that_the_container_user_can_append_to()
    {
        // Arrange
        var results = Path.Combine(DirectoryPath, "results");
        Directory.CreateDirectory(results);
        File.WriteAllText(Path.Combine(results, "k6.log"), "left over from an earlier run");

        // Act
        DistributedApplication.CreateBuilder([]).AddK6Scenario("smoke", DirectoryPath, "scenarios/smoke.js", results);

        // Assert
        var shared = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.GroupWrite
            | UnixFileMode.OtherRead | UnixFileMode.OtherWrite;
        foreach (var name in new[] { "k6.log", "k6-console.log" })
        {
            var path = Path.Combine(results, name);
            new FileInfo(path).Length.ShouldBe(0);
            File.GetUnixFileMode(path).ShouldBe(shared);
        }
    }

    [UnixFact]
    public void AddK6Scenario_replaces_a_linked_log_file_without_writing_through_the_link()
    {
        // Arrange
        var results = Path.Combine(DirectoryPath, "results");
        Directory.CreateDirectory(results);
        var decoy = Path.Combine(DirectoryPath, "decoy.txt");
        File.WriteAllText(decoy, "decoy");
        foreach (var name in new[] { "k6.log", "k6-console.log" })
        {
            File.CreateSymbolicLink(Path.Combine(results, name), decoy);
        }

        // Act
        DistributedApplication.CreateBuilder([]).AddK6Scenario("smoke", DirectoryPath, "scenarios/smoke.js", results);

        // Assert
        File.ReadAllText(decoy).ShouldBe("decoy");
        foreach (var name in new[] { "k6.log", "k6-console.log" })
        {
            var path = Path.Combine(results, name);
            new FileInfo(path).LinkTarget.ShouldBeNull();
            new FileInfo(path).Length.ShouldBe(0);
        }
    }

    [Fact]
    public async Task WithK6ClientCredentials_passes_the_token_endpoint_client_and_secret_as_environment()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);
        var identity = builder.AddContainer("identity", "quay.io/keycloak/keycloak").WithHttpEndpoint(targetPort: 8080, port: 18080, name: "http");
        var secret = builder.AddParameter("k6-client-secret", "secret-value", secret: true);
        var k6 = builder.AddK6Scenario("smoke", DirectoryPath, "scenarios/smoke.js", Path.Combine(DirectoryPath, "results"));

        // Act
        k6.WithK6ClientCredentials(identity, "/realms/app/protocol/openid-connect/token", "k6-smoke", secret);

        // Assert
        var environment = await AppHostModel.EvaluateEnvironment(k6.Resource, new DistributedApplicationExecutionContext(DistributedApplicationOperation.Run), TestContext.Current.CancellationToken);
        environment["SK_K6_CLIENT_ID"].ShouldBe("k6-smoke");
        environment["SK_K6_CLIENT_SECRET"].ShouldBe(secret.Resource);
        var host = (EndpointReferenceExpression)environment["SK_K6_TOKEN_HOST"];
        host.Property.ShouldBe(EndpointProperty.HostAndPort);
        host.Endpoint.Resource.Name.ShouldBe("identity");
        ((ReferenceExpression)environment["SK_K6_TOKEN_URL"]).ValueExpression.ShouldEndWith("/realms/app/protocol/openid-connect/token", StringComparison.Ordinal);
        k6.Resource.Annotations.OfType<WaitAnnotation>().Select(wait => wait.Resource.Name).ShouldContain("identity");
    }

    [Fact]
    public void AddK6Scenario_rejects_a_script_outside_the_script_directory()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);

        // Act
        Action act = () => builder.AddK6Scenario("smoke", DirectoryPath, "../escape.js", Path.Combine(DirectoryPath, "results"));

        // Assert
        act.ShouldThrow<ArgumentException>();
    }

    [Fact]
    public void Library_scripts_never_print_the_token_or_secret()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);
        var k6 = builder.AddK6Scenario("smoke", DirectoryPath, "scenarios/smoke.js", Path.Combine(DirectoryPath, "results"));
        var library = k6.Resource.Annotations.OfType<ContainerMountAnnotation>().Where(mount => mount.Target == "/k6lib").ShouldHaveSingleItem().Source!;

        // Act
        var source = string.Concat(Directory.GetFiles(library, "*.js").Select(File.ReadAllText));

        // Assert
        source.ShouldNotContain("console.", StringComparison.Ordinal);
    }

    [Fact]
    public void Summary_script_drops_setup_data_because_it_holds_the_access_token()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);
        var k6 = builder.AddK6Scenario("smoke", DirectoryPath, "scenarios/smoke.js", Path.Combine(DirectoryPath, "results"));
        var library = k6.Resource.Annotations.OfType<ContainerMountAnnotation>().Where(mount => mount.Target == "/k6lib").ShouldHaveSingleItem().Source!;

        // Act
        var source = File.ReadAllText(Path.Combine(library, "summary.js"));

        // Assert
        source.ShouldContain("delete summary.setup_data", StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithWebDashboard_enables_the_built_in_dashboard_on_an_external_endpoint_in_run_mode()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);
        var k6 = builder.AddK6Scenario("smoke", DirectoryPath, "scenarios/smoke.js", Path.Combine(DirectoryPath, "results"));

        // Act
        k6.WithWebDashboard();
        var environment = await AppHostModel.EvaluateEnvironment(k6.Resource, new DistributedApplicationExecutionContext(DistributedApplicationOperation.Run), TestContext.Current.CancellationToken);

        // Assert
        var dashboard = k6.Resource.Annotations.OfType<EndpointAnnotation>().ShouldHaveSingleItem(endpoint => endpoint.Name == "dashboard");
        dashboard.TargetPort.ShouldBe(5665);
        dashboard.IsExternal.ShouldBeTrue();
        dashboard.UriScheme.ShouldBe("http");
        environment["K6_WEB_DASHBOARD"].ShouldBe("true");
        environment["K6_WEB_DASHBOARD_HOST"].ShouldBe("0.0.0.0");
    }

    [Fact]
    public async Task WithWebDashboard_adds_nothing_when_publishing()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder(new DistributedApplicationOptions { Args = ["--publisher", "manifest", "--output-path", "manifest.json"] });
        var k6 = builder.AddK6Scenario("smoke", DirectoryPath, "scenarios/smoke.js", Path.Combine(DirectoryPath, "results"));

        // Act
        k6.WithWebDashboard();
        var environment = await AppHostModel.EvaluateEnvironment(k6.Resource, new DistributedApplicationExecutionContext(DistributedApplicationOperation.Run), TestContext.Current.CancellationToken);

        // Assert
        k6.Resource.Annotations.OfType<EndpointAnnotation>().ShouldNotContain(endpoint => endpoint.Name == "dashboard");
        environment.ContainsKey("K6_WEB_DASHBOARD").ShouldBeFalse();
    }
}
