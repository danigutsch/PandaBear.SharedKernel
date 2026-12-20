namespace SharedKernel.Secrets.Tests.Unit;

/// <summary>Checks encryption metadata for documents whose approved recipients must each hold the key directly.</summary>
[Trait(TestTraitNames.CapabilityName, "Secrets")]
public sealed class DirectAgeTests
{
    [Theory]
    [InlineData("\"shamir_threshold\":2")]
    [InlineData("\"ShAmIr_ThReShOlD\":\"1\"")]
    [InlineData("\"key_groups\":[{}]")]
    [InlineData("\"hckms\":\"broken\"")]
    [InlineData("\"pgp\":[{}]")]
    public void Indirect_or_ambiguous_metadata_is_refused_even_when_the_approved_recipients_match(string metadata)
    {
        // Arrange
        var document = SopsSamples.Json([TestRecipients.First, TestRecipients.Second], "," + metadata);

        // Act
        var result = SopsMetadataReader.ReadDirectAge(document, SopsFormat.Json);

        // Assert
        result.IsFailure.ShouldBeTrue();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void Each_age_recipient_can_have_a_direct_wrapping_with_a_trivial_threshold(int threshold)
    {
        // Arrange
        string[] recipients = [TestRecipients.First, TestRecipients.Second];
        var json = SopsSamples.Json(recipients, $",\"key_groups\":[],\"shamir_threshold\":{threshold}");

        // Act
        var yaml = SopsSamples.Yaml(recipients, $"    key_groups: []\n    shamir_threshold: {threshold}\n");

        // Assert
        SopsMetadataReader.ReadDirectAge(json, SopsFormat.Json).ShouldBeSuccess().Age.Count.ShouldBe(2);
        SopsMetadataReader.ReadDirectAge(yaml, SopsFormat.Yaml).ShouldBeSuccess().Age.Count.ShouldBe(2);
    }

    [Theory]
    [InlineData("    KEY_GROUPS: [{}]\n")]
    [InlineData("    key_groups:\n        - age: []\n")]
    [InlineData("    sHaMiR_ThReShOlD: 2\n")]
    public void YAML_direct_age_refuses_nontrivial_groups_or_thresholds(string metadata)
    {
        // Act
        var yaml = SopsSamples.Yaml([TestRecipients.First], metadata);

        // Assert
        SopsMetadataReader.ReadDirectAge(yaml, SopsFormat.Yaml).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void A_grouped_document_retains_its_reported_holders_but_fails_direct_age_validation()
    {
        // Arrange
        var document = SopsSamples.Json([TestRecipients.First, TestRecipients.Second]);

        // Act
        var grouped = document.Replace("\"age\":[", "\"key_groups\":[{\"age\":[", StringComparison.Ordinal)
            .Replace("],\"lastmodified\"", "]}],\"lastmodified\"", StringComparison.Ordinal);

        // Assert
        SopsMetadataReader.Read(grouped, SopsFormat.Json).ShouldBeSuccess().Age.Count.ShouldBe(2);
        SopsMetadataReader.ReadDirectAge(grouped, SopsFormat.Json).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void Documents_require_a_direct_recipient_and_unique_JSON_fields()
    {
        // Arrange
        var empty = SopsSamples.Json([]);

        // Act
        var duplicate = SopsSamples.Json([TestRecipients.First], dataMembers: ",\"repeat\":null,\"repeat\":null");

        // Assert
        SopsMetadataReader.ReadDirectAge(empty, SopsFormat.Json).IsFailure.ShouldBeTrue();
        SopsMetadataReader.ReadDirectAge(duplicate, SopsFormat.Json).IsFailure.ShouldBeTrue();
    }
}
