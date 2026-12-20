using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Validates the site-supplied transfer and the credential references passed to the private dispatcher.</summary>
public sealed class DnsTransferDeclarationTests
{
    private const string Document = """
        version: 1
        records: inventory/records.yml
        secrets: custody/credentials.sops.yaml
        primary: {api: "https://first.example", address: 192.0.2.10, user: primary, passwordRef: first}
        secondary: {api: "https://second.example", address: 192.0.2.11, user: secondary, passwordRef: second}
        transfer: {keyName: example-transfer, secretRef: transfer}
        """;

    [Fact]
    public async Task Projects_the_declared_pair_without_opening_the_referenced_files()
    {
        // Act
        var (exit, output) = await DnsTransferDeclarationFixture.Describe(Document);

        // Assert
        exit.ShouldBe(0);
        var config = JsonNode.Parse(output)!;
        config["version"]!.GetValue<int>().ShouldBe(1);
        config["primary"]!["address"]!.GetValue<string>().ShouldBe("192.0.2.10");
        config["secondary"]!["passwordRef"]!.GetValue<string>().ShouldBe("second");
        config["secrets"]!.GetValue<string>().ShouldBe("custody/credentials.sops.yaml");
        config["transfer"]!["keyName"]!.GetValue<string>().ShouldBe("example-transfer");
    }

    [Fact]
    public async Task Accepts_a_utf8_byte_order_mark_and_refuses_a_document_above_the_native_limit()
    {
        // Arrange
        var (valid, _) = await DnsTransferDeclarationFixture.Describe("\uFEFF" + Document);

        // Act
        var (oversized, output) = await DnsTransferDeclarationFixture.Describe(Document + "\n#" + new string('x', 1_048_576));

        // Assert
        valid.ShouldBe(0);
        oversized.ShouldBe(2);
        output.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("version: 1", "version: 2")]
    [InlineData("version: 1", "version: 1\\nversion: 1")]
    [InlineData("primary: {", "primary: {unknown: value, ")]
    [InlineData("passwordRef: second", "passwordRef: first")]
    [InlineData("secretRef: transfer", "secretRef: second")]
    [InlineData("inventory/records.yml", "../records.yml")]
    [InlineData("custody/credentials.sops.yaml", "/absolute/credentials")]
    [InlineData("192.0.2.11", "192.0.2.10")]
    [InlineData("https://second.example", "https://first.example")]
    [InlineData("example-transfer", "bad|name")]
    [InlineData("passwordRef: second", "passwordRef: []")]
    [InlineData("version: 1", "version: '1'")]
    [InlineData("records: inventory/records.yml", "recrets: inventory/records.yml")]
    [InlineData("transfer: {", "extra: {")]
    [InlineData("user: secondary", "passwordRef: second")]
    [InlineData("user: secondary", "user: null")]
    [InlineData("user: secondary", "user: &identity secondary")]
    [InlineData("user: secondary", "user: !text secondary")]
    [InlineData("secretRef: transfer", "secretRef: ~")]
    [InlineData("192.0.2.11", "'::ffff:192.0.2.10'")]
    [InlineData("192.0.2.11", "'::ffff:224.0.0.1'")]
    [InlineData("192.0.2.11", "224.0.0.1")]
    [InlineData("https://second.example", "https://FIRST.example.")]
    [InlineData("https://second.example", "https://someone@second.example")]
    public async Task Refuses_ambiguous_pairs_and_locators_without_returning_the_document(string from, string to)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(to);
        var document = Document.Replace(from, to.Replace("\\n", "\n", StringComparison.Ordinal), StringComparison.Ordinal);

        // Act
        var (exit, output) = await DnsTransferDeclarationFixture.Describe(document);

        // Assert
        exit.ShouldBe(2);
        output.ShouldBeEmpty();
    }
}
