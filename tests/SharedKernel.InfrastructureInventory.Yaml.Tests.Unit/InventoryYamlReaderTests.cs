using SharedKernel.Results;

namespace SharedKernel.InfrastructureInventory.Yaml.Tests.Unit;

/// <summary>Exercises the public reader with synthetic site documents.</summary>
public sealed class InventoryYamlReaderTests
{
    private const string Document = """
        schemaVersion: 1
        networks: [{id: first-net}]
        roles:
          - id: worker
            requiredHardwareFacts: [board]
        hosts:
          - id: example-node
            roles: [worker]
            addresses: [{network: first-net, value: '2001:db8::1'}]
            hardwareFacts: {board: "test α"}
        """;

    [Fact]
    public void Reads_the_site_into_a_validated_inventory()
    {
        // Act
        var inventory = InventoryYamlReader.Read(Document).ShouldBeSuccess();

        // Assert
        inventory.Networks.ShouldHaveSingleItem().Id.ShouldBe("first-net");
        inventory.Roles.ShouldHaveSingleItem().RequiredHardwareFacts.ShouldBe(["board"]);
        var host = inventory.Hosts.ShouldHaveSingleItem();
        host.Id.ShouldBe("example-node");
        host.RoleIds.ShouldBe(["worker"]);
        host.Addresses.ShouldHaveSingleItem().ShouldBe(new InventoryAddress("first-net", "2001:db8::1"));
        host.HardwareFacts["board"].ShouldBe("test α");
    }

    [Theory]
    [InlineData("schemaVersion: 1", "schemaVersion: 2")]
    [InlineData("schemaVersion: 1", "version: 1")]
    [InlineData("schemaVersion: 1", "SchemaVersion: 1")]
    [InlineData("schemaVersion: 1", "schemaVersion: 1\nschemaVersion: 1")]
    [InlineData("schemaVersion: 1", "schemaVersion: 1\nunknownPrivateField: name")]
    [InlineData("first-net}]", "first-net, extra: name}]")]
    [InlineData("requiredHardwareFacts: [board]", "requiredHardwareFacts: board")]
    [InlineData("roles: [worker]", "roles: [missing]")]
    [InlineData("roles: [worker]", "roles: &selected [worker]")]
    [InlineData("roles: [worker]", "roles: *selected")]
    [InlineData("id: worker", "id: !!str worker")]
    [InlineData("id: worker", "id: null")]
    [InlineData("schemaVersion: 1", "schemaVersion: [")]
    [InlineData("test α", "test α\", board: \"test β")]
    public void Rejects_unsupported_structure_and_invalid_references(string search, string replacement)
    {
        // Act
        var invalid = Document.Replace(search, replacement, StringComparison.Ordinal);

        // Assert
        InventoryYamlReader.Read(invalid).Status.ShouldBe(ResultStatus.Invalid);
    }

    [Fact]
    public void Rejects_a_second_document()
    {
        // Act, Assert
        InventoryYamlReader.Read(Document + "\n---\n" + Document).Status.ShouldBe(ResultStatus.Invalid);
    }

    [Fact]
    public void Reports_a_syntax_error_without_echoing_input()
    {
        // Act
        var result = InventoryYamlReader.Read("schemaVersion: [private-inventory-marker");

        // Assert
        result.Status.ShouldBe(ResultStatus.Invalid);
        result.ErrorDetails!.Detail.ShouldNotContain("private-inventory-marker", StringComparison.Ordinal);
    }

    [Fact]
    public void Rejects_input_over_the_document_size_limit()
    {
        // Act
        var oversized = "#" + new string('a', 1_048_576) + "\n" + Document;

        // Assert
        InventoryYamlReader.Read(oversized).Status.ShouldBe(ResultStatus.Invalid);
    }

    [Fact]
    public void Rejects_deeply_nested_input()
    {
        // Act
        var nested = new string('[', 80) + "value" + new string(']', 80);

        // Assert
        InventoryYamlReader.Read(nested).Status.ShouldBe(ResultStatus.Invalid);
    }

    [Fact]
    public void Reads_explicit_empty_recipient_groups_and_secret_references()
    {
        // Act
        var result = InventoryYamlReader.Read(Document + "\nrecipientGroups: []\nsecrets: []");

        // Assert
        result.ShouldBeSuccess();
    }

    [Theory]
    [InlineData("recipientGroups: {}")]
    [InlineData("recipientGroups: [{id: group, shared: perhaps, admins: [], owners: []}]")]
    [InlineData("recipientGroups: [{id: group, admins: [], owners: []}]")]
    [InlineData("secrets: [{path: encrypted, recipientGroup: nonexistent}]")]
    [InlineData("secrets: [{path: encrypted, recipientGroup: group, value: private-marker}]")]
    public void Rejects_invalid_recipient_declarations(string additionalFields)
    {
        // Act
        var result = InventoryYamlReader.Read(Document + "\n" + additionalFields);

        // Assert
        result.Status.ShouldBe(ResultStatus.Invalid);
        result.ErrorDetails!.Detail.ShouldNotContain("private-marker", StringComparison.Ordinal);
    }

    [Fact]
    public void Reads_the_site_access_and_address_projection_policy()
    {
        // Arrange
        const string declarations = """
            recipientGroups:
              - id: example-access
                shared: false
                admins: []
                owners: [age1pz4srxz4yn6h4puyx9mgzk63pn4tuhyla67rrglluyqjnlhyz5sqx2vc4h]
            secrets: [{path: data.sops.yaml, recipientGroup: example-access}]
            ansibleAddressVariables: {service_address: first-net}
            """;

        // Act
        var inventory = InventoryYamlReader.Read(Document + "\n" + declarations).ShouldBeSuccess();

        // Assert
        inventory.RecipientGroups.ShouldHaveSingleItem().Id.ShouldBe("example-access");
        inventory.Secrets.ShouldHaveSingleItem().ShouldBe(new InventorySecret("data.sops.yaml", "example-access"));
        inventory.AnsibleAddressVariables["service_address"].ShouldBe("first-net");
    }
}
