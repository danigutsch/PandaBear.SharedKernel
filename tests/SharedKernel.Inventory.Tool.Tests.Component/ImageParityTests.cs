using System.Runtime.Versioning;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves <c>images parity verify</c>: what the contract refuses, what it deliberately lets through, and that no value of a stack's environment is printed.</summary>
public sealed class ImageParityTests
{
    [Fact]
    public async Task A_stack_that_satisfies_the_contract_passes_and_asks_no_registry()
    {
        // Arrange
        using var f = new ImagesFixture();

        // Act
        var result = await f.CheckStack(ImagesDeclarations.Service($"    volumes:\n      - ${{DATA_ROOT}}/web:/data\n    environment:\n      DB_PASSWORD: {ImagesDeclarations.Secret}\n"));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldBe("OK app\n");
        f.Transports.ShouldBe(0);
    }

    [Theory]
    [InlineData("registry.example.test/team/web:latest", "app/web: image tag 'latest' floats")]
    [InlineData("registry.example.test/team/web:Edge", "app/web: image tag 'Edge' floats")]
    [InlineData("registry.example.test/team/web:latest@sha256:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", "app/web: image tag 'latest' floats")]
    [InlineData("registry.example.test/team/web", "app/web: image 'registry.example.test/team/web' has no tag")]
    [InlineData("localhost:5000/web", "app/web: image 'localhost:5000/web' has no tag")]
    public async Task A_floating_or_missing_tag_fails_and_a_digest_alone_passes(string image, string expected)
    {
        // Arrange
        using var f = new ImagesFixture();

        // Act
        var failing = await f.CheckStack(ImagesDeclarations.Service(string.Empty, image));

        // Assert
        failing.ShouldNotLeakSecrets();
        failing.ExitCode.ShouldBe(1);
        failing.Output.ShouldContain($"FAIL {expected}", StringComparison.Ordinal);
        var digestOnly = await f.CheckStack(ImagesDeclarations.Service(string.Empty, "registry.example.test/team/web@sha256:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"));
        digestOnly.ShouldNotLeakSecrets();
        digestOnly.ExitCode.ShouldBe(0, digestOnly.Output);
    }

    [Fact]
    public async Task Named_volumes_a_build_and_a_service_without_an_image_each_fail_by_name()
    {
        // Arrange
        using var f = new ImagesFixture();

        // Act
        var result = await f.CheckStack("volumes:\n  data: {}\nservices:\n  web:\n    build: .\n  other:\n    restart: always\n  odd: nope\n");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL app: declares named volumes; service data must be bind mounts under ${DATA_ROOT}", StringComparison.Ordinal);
        result.Output.ShouldContain("FAIL app/web: uses build:, which is not reproducible on a standby host", StringComparison.Ordinal);
        result.Output.ShouldContain("FAIL app/web: service has no image", StringComparison.Ordinal);
        result.Output.ShouldContain("FAIL app/other: service has no image", StringComparison.Ordinal);
        result.Output.ShouldContain("FAIL app/odd: service is not a mapping", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("/srv/data:/data", "absolute host path '/srv/data' is not portable")]
    [InlineData("data:/data", "mount source 'data' is neither a declared data path nor a relative path")]
    [InlineData("${UNDOCUMENTED}/x:/data", "mount source '${UNDOCUMENTED}/x' uses a variable that .env.example does not document")]
    [InlineData("${ABS}/x:/data", "absolute host path '${ABS}/x' is not portable")]
    [InlineData("/:/host:rw", "absolute host path '/' is not portable")]
    public async Task A_mount_that_is_not_a_bind_mount_under_the_data_root_or_a_relative_path_fails(string mount, string expected)
    {
        // Arrange
        using var f = new ImagesFixture();

        // Act
        var result = await f.CheckStack(ImagesDeclarations.Service($"    volumes:\n      - \"{mount}\"\n"), "DATA_ROOT=.\nABS=/etc\n");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFailTheWebService(expected);
    }

    [Theory]
    [InlineData("${DATA_ROOT}/web:/data")]
    [InlineData("./config:/etc/app:ro")]
    [InlineData("${CONF:?required}/file.conf:/etc/file.conf:ro")]
    [InlineData("${MISSING:-./fallback:path}/data:/data")]
    [InlineData("/:/host:ro,rslave")]
    [InlineData("${ABS}/web:/data")]
    public async Task Documented_relative_and_data_root_mounts_and_the_read_only_host_root_pass(string mount)
    {
        // Arrange
        using var f = new ImagesFixture();

        // Act
        var result = await f.CheckStack(ImagesDeclarations.Service($"    volumes:\n      - \"{mount}\"\n"), "DATA_ROOT=/srv/portable\nCONF=./config\nABS=/srv/portable/web\n");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
    }

    [Fact]
    public async Task A_long_syntax_volume_is_refused_and_the_data_root_may_not_be_escaped_with_dot_dot()
    {
        // Arrange
        using var f = new ImagesFixture();

        // Act
        var result = await f.CheckStack(ImagesDeclarations.Service("    volumes:\n      - type: bind\n        source: ./x\n        target: /x\n      - \"${ESC}/web:/data\"\n"), "DATA_ROOT=/srv/portable\nESC=/srv/portable/../other\n");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFailTheWebService("non-string volume entry");
        result.Output.ShouldContain("absolute host path '${ESC}/web' is not portable", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("registry.example.test/team/postgres:18.4-alpine", "", "postgres service declares no stop_grace_period")]
    [InlineData("registry.example.test/team/postgres:18.4-alpine", "    stop_grace_period: 30s\n", "stop_grace_period '30s' is below the 60s floor for a postgres service")]
    [InlineData("registry.example.test/team/postgres:18.4-alpine", "    stop_grace_period: 500ms\n", "stop_grace_period '500ms' is not a duration compose can read")]
    [InlineData("registry.example.test/team/postgres:18.4-alpine", "    stop_grace_period: soon\n", "stop_grace_period 'soon' is not a duration compose can read")]
    [InlineData("registry.example.test/team/valkey:9.0.1", "    stop_grace_period: 10\n", "stop_grace_period '10' is below the 20s floor for a valkey service")]
    [InlineData("registry.example.test/team/postgres:18.4-alpine", "    stop_grace_period: 2m\n    stop_signal: SIGTERM\n", "declares stop_signal 'SIGTERM'")]
    public async Task A_stateful_service_needs_time_to_stop_and_keeps_the_stop_signal_of_its_image(string image, string body, string expected)
    {
        // Arrange
        using var f = new ImagesFixture();

        // Act
        var result = await f.CheckStack(ImagesDeclarations.Service(body, image));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFailTheWebService(expected);
    }

    [Theory]
    [InlineData("registry.example.test/team/postgres:18.4-alpine", "    stop_grace_period: 1m\n")]
    [InlineData("registry.example.test/team/valkey:9.0.1", "    stop_grace_period: 30\n")]
    [InlineData("registry.example.test/prometheuscommunity/postgres-exporter:v0.20.1", "")]
    [InlineData("registry.example.test/team/mongo:7.0.1", "")]
    [InlineData("registry.example.test/team/postgres:18.4-alpine", "    stop_grace_period: 1m30s\n    stop_signal: ~\n")]
    public async Task A_stateful_service_with_enough_time_and_an_image_without_a_declared_floor_pass(string image, string body)
    {
        // Arrange
        using var f = new ImagesFixture();

        // Act
        var result = await f.CheckStack(ImagesDeclarations.Service(body, image));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
    }

    [Fact]
    public async Task A_postgres_major_that_differs_from_the_counterpart_in_the_declared_catalog_fails_and_a_matching_one_passes()
    {
        // Arrange
        using var f = new ImagesFixture();
        f.Write("catalog.yml", "truenas_apps:\n  - name: app\n    values:\n      db:\n        postgres_image_selector: postgres_17_image\n  - name: broken\n    values: nope\n");
        var layout = "  catalog:\n    file: catalog.yml\n    list: truenas_apps\n    sections: values\n    selector: postgres_image_selector\n";
        var compose = ImagesDeclarations.Service("    stop_grace_period: 2m\n", "registry.example.test/team/postgres:18.4-alpine");

        // Act
        var result = await f.CheckStack(compose, extra: layout);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldFailTheWebService("postgres major 18 does not match the counterpart's 17");
        var stack = await f.CheckStack(compose.Replace("18.4", "17.4", StringComparison.Ordinal), extra: layout);
        stack.ShouldNotLeakSecrets();
        stack.ExitCode.ShouldBe(0);
        var unreadable = await f.CheckStack(compose, extra: layout.Replace("catalog.yml", "absent.yml", StringComparison.Ordinal));
        unreadable.ShouldNotLeakSecrets();
        unreadable.ExitCode.ShouldBe(2);
        unreadable.Output.ShouldContain("the stacks or the catalog cannot be read. The file does not exist.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_catalog_with_other_key_names_and_a_stack_suffix_is_read_as_declared_and_nothing_else()
    {
        // Arrange
        using var f = new ImagesFixture();
        f.Write("catalog.yml", "deployments:\n  - title: app\n    blocks:\n      main:\n        db_hint: pg-v16-x\n      other:\n        unrelated: 99\n");
        var layout = "  catalog:\n    file: catalog.yml\n    list: deployments\n    name: title\n    sections: blocks\n    selector: db_hint\n    stackSuffix: -app\n";
        var compose = ImagesDeclarations.Service("    stop_grace_period: 2m\n", "registry.example.test/team/postgres:17.4-alpine");
        f.Write("compose/app/compose.yaml", compose);
        f.Write("compose/app/.env.example", "DATA_ROOT=.\n");
        f.Write("compose/app-app/compose.yaml", compose);
        f.Write("compose/app-app/.env.example", "DATA_ROOT=.\n");

        // Act
        var mismatch = await f.Run("parity verify", ImagesDeclarations.Parity(layout));

        // Assert
        mismatch.ShouldNotLeakSecrets();
        mismatch.ShouldFailTheWebService("postgres major 17 does not match the counterpart's 16");
        mismatch.Output.ShouldContain("FAIL app-app/web: postgres major 17 does not match the counterpart's 16", StringComparison.Ordinal);
        f.Write("compose/app/compose.yaml", compose.Replace("17.4", "16.4", StringComparison.Ordinal));
        f.Write("compose/app-app/compose.yaml", compose.Replace("17.4", "16.4", StringComparison.Ordinal));
        var parity = await f.Run("parity verify", ImagesDeclarations.Parity(layout));
        parity.ShouldNotLeakSecrets();
        parity.ExitCode.ShouldBe(0);
        var appsParity = await f.Run("parity verify", ImagesDeclarations.Parity(layout.Replace("list: deployments", "list: apps", StringComparison.Ordinal)));
        appsParity.ShouldNotLeakSecrets();
        appsParity.ExitCode.ShouldBe(0);
    }

    [Theory]
    [InlineData("db_hint: none")]
    [InlineData("db_hint: v12345")]
    public async Task A_selector_without_a_usable_number_fails_naming_the_app(string line)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(line);
        using var f = new ImagesFixture();
        f.Write("catalog.yml", $"deployments:\n  - title: shop\n    blocks:\n      main:\n        {line}\n");

        // Act
        var result = await f.CheckStack(ImagesDeclarations.Service(string.Empty), extra: "  catalog:\n    file: catalog.yml\n    list: deployments\n    name: title\n    sections: blocks\n    selector: db_hint\n");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("The catalog selector of app 'shop' holds no number of one to four digits.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_stack_without_a_compose_file_fails_unless_it_is_declared_config_only_with_a_reason()
    {
        // Arrange
        using var f = new ImagesFixture();
        f.Write("compose/gatus/config.yaml", "endpoints: []\n");
        f.Write("compose/other/readme.md", "x\n");

        // Act
        var failing = await f.Run("parity verify", ImagesDeclarations.Parity());

        // Assert
        failing.ShouldNotLeakSecrets();
        failing.ExitCode.ShouldBe(1);
        failing.Output.ShouldContain("FAIL gatus: no compose.yaml", StringComparison.Ordinal);
        failing.Output.ShouldContain("FAIL other: no compose.yaml", StringComparison.Ordinal);
        var declared = await f.Run("parity verify", ImagesDeclarations.Parity("  configOnly:\n    - name: gatus\n      reason: catalog app, no standby\n    - name: other\n      reason: notes only\n"));
        declared.ShouldNotLeakSecrets();
        declared.ExitCode.ShouldBe(0, declared.Output);
        declared.Output.ShouldContain("OK gatus (config only: catalog app, no standby)", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_stack_without_an_example_file_an_unreadable_compose_file_and_an_empty_root_each_fail()
    {
        // Arrange
        using var f = new ImagesFixture();

        // Act
        var missing = await f.CheckStack(ImagesDeclarations.Service(string.Empty), env: string.Empty);

        // Assert
        missing.ShouldNotLeakSecrets();
        missing.Output.ShouldContain("FAIL app: no .env.example: the stack's inputs are undocumented", StringComparison.Ordinal);
        var unreadable = await f.CheckStack("services: [\n");
        unreadable.ShouldNotLeakSecrets();
        unreadable.ExitCode.ShouldBe(1);
        unreadable.Output.ShouldContain("FAIL app: the stack cannot be read:", StringComparison.Ordinal);
        var noServices = await f.CheckStack("services: {}\n");
        noServices.ShouldNotLeakSecrets();
        noServices.Output.ShouldContain("FAIL app: declares no services", StringComparison.Ordinal);
        var list = await f.CheckStack("- a\n");
        list.ShouldNotLeakSecrets();
        list.Output.ShouldContain("FAIL app: compose.yaml did not parse to a mapping", StringComparison.Ordinal);
        Directory.Delete(Path.Join(f.Directory, "compose", "app"), recursive: true);
        var empty = await f.Run("parity verify", ImagesDeclarations.Parity());
        empty.ShouldNotLeakSecrets();
        empty.ExitCode.ShouldBe(2);
        empty.Output.ShouldContain("compose: no stack directory found, so nothing is proven", StringComparison.Ordinal);
        Directory.Delete(Path.Join(f.Directory, "compose"));
        var unreadableParity = await f.Run("parity verify", ImagesDeclarations.Parity());
        unreadableParity.ShouldNotLeakSecrets();
        unreadableParity.Output.ShouldContain("the stacks or the catalog cannot be read.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Comments_ordering_and_environment_values_are_not_part_of_what_is_compared_or_printed()
    {
        // Arrange
        using var f = new ImagesFixture();
        var one = ImagesDeclarations.Service("    # a note\n    environment:\n      A: one\n      B: two\n    restart: always\n");
        var other = ImagesDeclarations.Service("    restart: always\n    environment:\n      B: changed-secret-value\n      A: other\n");

        // Act, Assert
        var first = await f.CheckStack(one);
        first.ShouldNotLeakSecrets();
        first.Output.ShouldBe("OK app\n");
        var second = await f.CheckStack(other);
        second.ShouldNotLeakSecrets();
        second.Output.ShouldBe("OK app\n");
    }

    [Fact]
    public async Task A_stack_directory_that_is_a_symbolic_link_is_not_followed_and_fails()
    {
        // Arrange
        using var f = new ImagesFixture();
        f.Write("elsewhere/compose.yaml", ImagesDeclarations.Service(string.Empty));
        Directory.CreateDirectory(Path.Join(f.Directory, "compose"));
        Directory.CreateSymbolicLink(Path.Join(f.Directory, "compose", "linked"), Path.Join(f.Directory, "elsewhere"));

        // Act
        var result = await f.Run("parity verify", ImagesDeclarations.Parity());

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("compose/linked is a symbolic link.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("volumes: false\n", 0)]
    [InlineData("volumes: 0\n", 0)]
    [InlineData("volumes:\n", 0)]
    [InlineData("volumes: []\n", 0)]
    [InlineData("volumes: [data]\n", 1)]
    [InlineData("volumes: yes\n", 1)]
    public async Task Only_a_top_level_volumes_section_that_declares_something_is_a_named_volume(string section, int exit)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(section);
        using var f = new ImagesFixture();

        // Act
        var result = await f.CheckStack(section + ImagesDeclarations.Service(string.Empty));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(exit, result.Output);
    }

    [Fact]
    public async Task A_compose_root_that_is_a_file_is_unreadable_without_its_path()
    {
        // Arrange
        using var f = new ImagesFixture();
        f.Write("compose", "not a directory\n");

        // Act
        var result = await f.Run("parity verify", ImagesDeclarations.Parity());

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("the stacks or the catalog cannot be read.", StringComparison.Ordinal);
    }

    [UnprivilegedUnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_compose_root_that_cannot_be_listed_is_reported_without_its_path()
    {
        // Arrange
        using var f = new ImagesFixture();
        f.Write("compose/app/compose.yaml", ImagesDeclarations.Service(string.Empty));
        using var denied = new ReadOnlyDirectory(Path.Join(f.Directory, "compose"), UnixFileMode.None);

        // Act
        var result = await f.Run("parity verify", ImagesDeclarations.Parity());

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("compose cannot be read.", StringComparison.Ordinal);
    }
}
