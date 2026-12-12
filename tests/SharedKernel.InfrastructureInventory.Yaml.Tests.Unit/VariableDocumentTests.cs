using SharedKernel.Results;

namespace SharedKernel.InfrastructureInventory.Yaml.Tests.Unit;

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
    [InlineData("x: &first value\ny: &first duplicate")]
    [InlineData("x: &ref !site/address [lab, lan]")]
    [InlineData("{'': value}")]
    [InlineData("[one, two]")]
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

    [Theory]
    [InlineData("settings: {<<: ordinary}")]
    [InlineData("a: &v scalar\nsettings: {<<: *v}")]
    [InlineData("a: &v [ scalar ]\nsettings: {<<: *v}")]
    [InlineData("a: &v {port: 42}\nsettings: {<<: [*v, scalar]}")]
    public void Rejects_values_that_native_yaml_cannot_merge(string template)
    {
        // Act
        var result = InventoryVariableRenderer.Render(VariableSite.WithTemplate(template), VariableSite.File);

        // Assert
        result.Status.ShouldBe(ResultStatus.Invalid);
    }

    [Theory]
    [InlineData("base: &base {port: 42}\nservices: {<<: [*base, {enabled: true}]}")]
    [InlineData("base: &base [{port: 42}]\nservices: {<<: *base}")]
    [InlineData("services: {<<: {port: 42}, '<<': 'literal value'}")]
    public void Preserves_native_mapping_merges_and_quoted_literal_keys(string template)
    {
        // Act
        var result = InventoryVariableRenderer.Render(VariableSite.WithTemplate(template), VariableSite.File);

        // Assert
        result.ShouldBeSuccess().ShouldBe(template + "\n");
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

    [Fact]
    public void Refuses_an_oversized_input_before_parsing()
    {
        // Arrange
        var site = VariableSite.WithTemplate(new string('x', 1_048_577));

        // Act
        var result = InventoryVariableRenderer.Render(site, VariableSite.File);

        // Assert
        result.Status.ShouldBe(ResultStatus.Invalid);
        result.ErrorDetails!.Detail.ShouldContain("exceeds the size limit", StringComparison.Ordinal);
    }

    [Fact]
    public void Escaping_a_native_value_cannot_exceed_the_rendered_size_limit()
    {
        // Arrange
        var site = VariableSite.WithTemplate("value: !site/fact [lab, board]");
        var facts = new Dictionary<string, string> { ["board"] = new string('\n', 200_000) };
        site = site with { Hosts = [site.Hosts[0] with { HardwareFacts = facts }] };

        // Act
        var result = InventoryVariableRenderer.Render(site, VariableSite.File);

        // Assert
        result.Status.ShouldBe(ResultStatus.Invalid);
        result.ErrorDetails!.Detail.ShouldContain("rendered variable document", StringComparison.Ordinal);
    }

    [Fact]
    public void Emits_all_role_members_in_ordinal_order_and_empty_roles_as_a_sequence()
    {
        // Arrange
        var site = VariableSite.WithTemplate("members: !site/members worker\nothers: !site/members spare");
        site = site with { Hosts = [site.Hosts[0], site.Hosts[0] with { Id = "alpha" }], Roles = [.. site.Roles, new InventoryRole("spare", [])] };

        // Act
        var output = InventoryVariableRenderer.Render(site, VariableSite.File).ShouldBeSuccess();

        // Assert
        output.ShouldBe("members: [\"alpha\",\"lab\"]\nothers: []\n");
    }
}
