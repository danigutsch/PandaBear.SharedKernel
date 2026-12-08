using System.CommandLine.Parsing;
using static SharedKernel.Inventory.Tool.Tests.Component.InventoryCommandHarness;
using System.Text.Json;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Exercises site files through the operator's command line.</summary>
public sealed class InventoryCommandTests
{
    [Fact]
    public async Task Validate_and_render_use_the_site_supplied_by_the_operator()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var site = Path.Combine(root.Path, "my lab.yaml");
        var example = Path.Combine(RepositoryRoot.Locate("SharedKernel.slnx"), "samples", "homelab", "site.yaml");
        File.Copy(example, site);

        // Act
        var validation = await Invoke("validate", "--site", site);
        var rendering = await Invoke("render", "--site", site, "--connection-network", "management");

        // Assert
        validation.ExitCode.ShouldBe(0);
        validation.Error.ShouldBe(string.Empty);
        rendering.ExitCode.ShouldBe(0);
        rendering.Error.ShouldBe(string.Empty);
        using var document = JsonDocument.Parse(rendering.Output);
        document.RootElement.GetProperty("all").GetProperty("hosts").GetProperty("lab-node")
            .GetProperty("ansible_host").GetString().ShouldBe("192.0.2.41");
    }

    [Fact]
    public async Task Check_secrets_verifies_the_encrypted_file_relative_to_the_site()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var sample = Path.Combine(RepositoryRoot.Locate("SharedKernel.slnx"), "samples", "homelab");
        var site = Path.Combine(root.Path, "test.yaml");
        File.Copy(Path.Combine(sample, "site.yaml"), site);

        // Act
        var missing = await Invoke("check-secrets", "--site", site);
        File.Copy(Path.Combine(sample, "shared.sops.yaml"), Path.Combine(root.Path, "shared.sops.yaml"));
        var verified = await Invoke("check-secrets", "--site", site);

        // Assert
        missing.ExitCode.ShouldBe(1);
        missing.Error.ShouldContain("secrets[0].path", StringComparison.Ordinal);
        verified.ExitCode.ShouldBe(0);
        verified.Error.ShouldBe(string.Empty);
        verified.Output.ShouldBe(string.Empty);
    }

    [Fact]
    public async Task Lists_declared_document_destinations_in_ordinal_order()
    {
        // Arrange
        var site = Path.Combine(RepositoryRoot.Locate("SharedKernel.slnx"), "samples", "homelab", "site.yaml");

        // Act
        var listed = await Invoke("list-documents", "--site", site);

        // Assert
        listed.ExitCode.ShouldBe(0);
        listed.Output.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).ShouldBe([".chezmoidata/service.yaml", "group_vars/forge/service.yaml"]);
    }

    [Theory]
    [InlineData("group_vars/forge/service.yaml", "forge_hosts: [\"lab-node\"]\nlisten_address: \"192.0.2.41\"\n")]
    [InlineData(".chezmoidata/service.yaml", "forgeHost: \"192.0.2.41\"\narchitecture: \"x86_64\"\n")]
    public async Task Projects_site_addresses_and_roles_into_native_variable_documents(string destination, string expected)
    {
        // Arrange
        var site = Path.Combine(RepositoryRoot.Locate("SharedKernel.slnx"), "samples", "homelab", "site.yaml");

        // Act
        var rendered = await Invoke("render", "--site", site, "--document", destination);

        // Assert
        rendered.ExitCode.ShouldBe(0);
        rendered.Error.ShouldBe(string.Empty);
        rendered.Output.ShouldBe(expected);
    }

    [Theory]
    [InlineData("group_vars/forge/service.yaml", "management", "only for a host inventory")]
    [InlineData("group_vars/all/missing.yaml", null, "Select a declared")]
    public async Task Reports_variable_document_selection_errors_without_output(string document, string? network, string detail)
    {
        // Arrange
        var site = Path.Combine(RepositoryRoot.Locate("SharedKernel.slnx"), "samples", "homelab", "site.yaml");
        string[] args = ["render", "--site", site, "--document", document];
        if (network is not null)
        {
            args = [.. args, "--connection-network", network];
        }

        // Act
        var result = await Invoke(args);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldBe(string.Empty);
        result.Error.ShouldContain(detail, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("schemaVersion: unexpected-private-marker")]
    [InlineData("schemaVersion: 999")]
    public async Task Invalid_input_emits_a_diagnostic_and_no_inventory(string content)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var site = Path.Combine(root.Path, "site.yaml");
        await File.WriteAllTextAsync(site, content, TestContext.Current.CancellationToken);

        // Act
        var result = await Invoke("render", "--site", site);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldBe(string.Empty);
        result.Error.ShouldNotBe(string.Empty);
        result.Error.ShouldNotContain("unexpected-private-marker", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_unreadable_site_reports_an_error_without_a_document()
    {
        // Arrange
        using var root = new TemporaryDirectory();

        // Act
        var result = await Invoke("validate", "--site", Path.Combine(root.Path, "absent.yaml"));

        // Assert
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldBe(string.Empty);
        result.Error.ShouldContain("cannot be read", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("plan")]
    [InlineData("apply")]
    [InlineData("verify")]
    public async Task Host_commands_require_explicit_management_access(string verb)
    {
        // Arrange
        var sample = Path.Combine(RepositoryRoot.Locate("SharedKernel.slnx"), "samples", "homelab", "site.yaml");

        // Act
        var result = await Invoke("host", verb, "--site", sample, "--host", "lab-node");

        // Assert
        result.ExitCode.ShouldBe(1);
        result.Error.ShouldContain("management endpoint", StringComparison.Ordinal);
        result.Output.ShouldBe(string.Empty);
    }

    [Fact]
    public void Documented_commands_are_accepted_by_the_command_tree()
    {
        // Arrange
        var root = InventoryCommandLine.Create();
        var readme = Path.Combine(RepositoryRoot.Locate("SharedKernel.slnx"), "tools", "SharedKernel.Inventory.Tool", "README.md");
        var examples = ReadmeCommandLines.Find(File.ReadAllText(readme), "dotnet tool run inventory --");

        // Act
        var errors = examples.SelectMany(line => root.Parse([.. CommandLineParser.SplitCommandLine(line)]).Errors).ToArray();

        // Assert
        examples.ShouldNotBeEmpty();
        errors.ShouldBeEmpty();
    }
}
