using System.Text;
using SharedKernel.Testing;

namespace SharedKernel.InfrastructureInventory.Yaml.Tests.Unit;

/// <summary>Exercises the bounded UTF-8 site reader used by both command-line entry points.</summary>
public sealed class SiteFileTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Reads_site_files_with_or_without_a_byte_order_mark(bool preamble)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var path = Path.Join(root.Path, "site.yaml");
        const string EmptySite = "schemaVersion: 1\nnetworks: []\nroles: []\nhosts: []\n";
        await File.WriteAllTextAsync(path, EmptySite, new UTF8Encoding(preamble), TestContext.Current.CancellationToken);

        // Act
        var result = await InventoryYamlReader.ReadFile(path, TestContext.Current.CancellationToken);

        // Assert
        result.ShouldBeSuccess().Services.ShouldBeEmpty();
    }

    [Fact]
    public async Task Rejects_unreadable_malformed_and_oversized_site_files_without_disclosing_their_contents()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var path = Path.Join(root.Path, "site.yaml");

        // Act
        var missing = await InventoryYamlReader.ReadFile(path, TestContext.Current.CancellationToken);

        // Assert
        missing.ErrorDetails!.Detail.ShouldContain("cannot be read", StringComparison.Ordinal);
        await File.WriteAllBytesAsync(path, [0xff], TestContext.Current.CancellationToken);
        var malformed = await InventoryYamlReader.ReadFile(path, TestContext.Current.CancellationToken);
        malformed.ErrorDetails!.Detail.ShouldContain("UTF-8", StringComparison.Ordinal);
        using (var stream = File.OpenWrite(path))
        {
            stream.SetLength((1024 * 1024) + 1);
        }

        var oversized = await InventoryYamlReader.ReadFile(path, TestContext.Current.CancellationToken);
        oversized.ErrorDetails!.Detail.ShouldContain("1 MiB", StringComparison.Ordinal);
    }
}
