using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Yaml;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>The synthetic Paperless site that the tests read from <c>Sites/paperless.yaml</c> and its one archive service.</summary>
/// <param name="Site">The loaded site.</param>
/// <param name="Archive">The one Paperless service of the site.</param>
internal sealed record PaperlessSample(InfrastructureInventory.Inventory Site, PaperlessService Archive)
{
    /// <summary>Reads the synthetic site and finds its archive service.</summary>
    /// <exception cref="InvalidOperationException">The sample file does not hold exactly one valid Paperless service.</exception>
    public static async Task<PaperlessSample> Load()
    {
        var path = Path.Join(AppContext.BaseDirectory, "Sites", "paperless.yaml");
        var read = await InventoryYamlReader.ReadFile(path, TestContext.Current.CancellationToken);
        if (!read.IsSuccess)
        {
            throw new InvalidOperationException($"The sample site {path} does not load: {read.Status}.");
        }

        var archives = read.Value.Services.OfType<PaperlessService>().ToArray();
        return archives.Length == 1
            ? new PaperlessSample(read.Value, archives[0])
            : throw new InvalidOperationException($"The sample site {path} holds {archives.Length} Paperless services instead of one.");
    }
}
