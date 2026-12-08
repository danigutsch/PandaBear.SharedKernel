using SharedKernel.Results;

namespace SharedKernel.InfrastructureInventory.Yaml.Tests;

/// <summary>Exercises the consumer-native variable documents independently from the host inventory projection.</summary>
public sealed class VariableDocumentTests
{
    [Fact]
    public void Preserves_typed_native_data_aliases_and_template_expressions()
    {
        // Arrange
        const string template = """
            defaults: &common
              enabled: true
              date: 2026-01-10
              port: 0400
            service:
              <<: *common
              address: !site/address [lab, lan]
            """;

        // Act
        var output = InventoryVariableRenderer.Render(VariableSite.WithTemplate(template), VariableSite.File).ShouldBeSuccess();

        // Assert
        output.ShouldBe(template.Replace("!site/address [lab, lan]", "\"192.0.2.2\"", StringComparison.Ordinal) + "\n");
    }

    [Theory]
    [InlineData("x: !site/members missing")]
    [InlineData("x: !site/address [lab, other]")]
    [InlineData("x: !site/fact [lab, missing]")]
    [InlineData("x: !site/address [missing, lan]")]
    [InlineData("x: !site/address [lab, lan, extra]")]
    [InlineData("x: !site/address\n  - lab\n  - lan\ny: true")]
    [InlineData("x: !unsupported marker")]
    [InlineData("x: &loop [*loop]")]
    [InlineData("x: *undefined")]
    [InlineData("x: true\nx: false")]
    [InlineData("---\nx: true\n---\nx: false")]
    public void Rejects_ambiguous_documents_and_dangling_references_without_echoing_input(string template)
    {
        // Act
        var result = InventoryVariableRenderer.Render(VariableSite.WithTemplate(template), VariableSite.File);

        // Assert
        result.Status.ShouldBe(ResultStatus.Invalid);
        result.ErrorDetails!.Detail.ShouldNotContain("marker", StringComparison.Ordinal);
    }

    [Fact]
    public void Expanded_aliases_cannot_exceed_the_document_limit()
    {
        // Arrange
        var block = new string('x', 64 * 1024);
        var aliases = string.Join(", ", Enumerable.Repeat("*block", 24));
        var site = VariableSite.WithTemplate($"block: &block {block}\nvalues: [{aliases}]");

        // Act
        var result = InventoryVariableRenderer.Render(site, VariableSite.File);

        // Assert
        result.Status.ShouldBe(ResultStatus.Invalid);
        result.ErrorDetails!.Detail.ShouldContain("size limit", StringComparison.Ordinal);
    }

    [Fact]
    public void Hardware_text_is_emitted_as_one_yaml_string()
    {
        // Arrange
        var template = "native: 'a: b'\nvalue: !site/fact [lab, board]\n";
        var value = "line\n\"indented\"\\path\u2028🌍";
        var site = VariableSite.WithTemplate(template);
        site = site with { Hosts = [site.Hosts[0] with { HardwareFacts = new Dictionary<string, string> { ["board"] = value } }] };

        // Act
        var output = InventoryVariableRenderer.Render(site, VariableSite.File).ShouldBeSuccess();

        // Assert
        output.ShouldBe("native: 'a: b'\nvalue: \"line\\u000A\\\"indented\\\"\\\\path\\u2028🌍\"\n");
    }

    [Theory]
    [InlineData("../out.yml")]
    [InlineData("group_vars/unknown/data.yml")]
    [InlineData(".chezmoidata/../out.yml")]
    [InlineData("group_vars/all/example.sops.yaml")]
    public void Only_declared_private_variable_destinations_can_be_rendered(string name)
    {
        // Act
        var result = InventoryVariableRenderer.Render(VariableSite.WithTemplate("x: 1", name), name);

        // Assert
        result.Status.ShouldBe(ResultStatus.Invalid);
    }
}
