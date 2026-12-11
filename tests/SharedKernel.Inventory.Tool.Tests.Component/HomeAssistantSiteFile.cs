namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Writes a declaration next to the fixture's other files and reads it the way every command does.</summary>
internal static class HomeAssistantSiteFile
{
    /// <summary>Reads the given declaration as a Home Assistant site.</summary>
    internal static async Task<HomeAssistantSite> Read(HomeAssistantApplianceFixture fixture, string declaration)
    {
        var path = fixture.Scratch("read-site.yml");
        await File.WriteAllTextAsync(path, declaration, TestContext.Current.CancellationToken);
        return await HomeAssistantSite.Read(path, TestContext.Current.CancellationToken);
    }
}
