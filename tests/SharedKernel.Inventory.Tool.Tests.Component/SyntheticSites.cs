namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Finds the synthetic sites by name.</summary>
internal static class SyntheticSites
{
    /// <summary>Creates the named site.</summary>
    /// <param name="name"><c>alpha</c> or <c>bravo</c>.</param>
    internal static SyntheticSite Named(string name) => name == "alpha" ? AlphaSite.Create() : BravoSite.Create();
}
