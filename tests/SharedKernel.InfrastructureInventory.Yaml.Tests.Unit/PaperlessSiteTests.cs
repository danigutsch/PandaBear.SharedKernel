namespace SharedKernel.InfrastructureInventory.Yaml.Tests.Unit;

/// <summary>Proves the protected document archive and distinct local and library roots through the versioned schema.</summary>
public sealed class PaperlessSiteTests
{
    [Fact]
    public async Task Accepts_the_document_library_and_its_independent_original_receipt()
    {
        var result = await InventoryYamlReader.ReadFile(Path.Join(AppContext.BaseDirectory, "Sites", "paperless.yaml"), TestContext.Current.CancellationToken);

        result.ShouldBeSuccess().Services.ShouldHaveSingleItem().Id.ShouldBe("archive");
    }

    [Theory]
    [InlineData("externalUrl: https://archive.example.test/", "externalUrl: malformed")]
    [InlineData("password:", "unknown:")]
    [InlineData("documentId: 1", "documentId: unknown")]
    [InlineData("libraryMarkerSha256:", "wrongMarker:")]
    public async Task Refuses_malformed_native_inputs(string before, string after)
    {
        var text = await File.ReadAllTextAsync(Path.Join(AppContext.BaseDirectory, "Sites", "paperless.yaml"), TestContext.Current.CancellationToken);
        var changed = text.Replace(before, after, StringComparison.Ordinal);
        changed.ShouldNotBe(text);

        InventoryYamlReader.Read(changed).IsFailure.ShouldBeTrue();
    }
}
