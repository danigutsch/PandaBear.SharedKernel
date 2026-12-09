namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Creates a symbolic link inside a fixture's directory.</summary>
internal static class EndpointInputLinks
{
    /// <summary>Links <c>linked</c> to the fixture's <c>elsewhere</c> directory and returns the link's name.</summary>
    /// <param name="fixture">The fixture whose directory holds the link.</param>
    internal static Task<string> Create(EndpointsFixture fixture)
    {
        Directory.CreateSymbolicLink(Path.Join(fixture.Directory, "linked"), Path.Join(fixture.Directory, "elsewhere"));
        return Task.FromResult("linked");
    }
}
