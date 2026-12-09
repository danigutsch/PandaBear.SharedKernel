namespace SharedKernel.Inventory.Tool;

/// <summary>One declared media library.</summary>
/// <param name="Name">The library name.</param>
/// <param name="CollectionType">The collection type the API accepts, such as <c>movies</c>.</param>
/// <param name="Path">The folder on the server that the library reads.</param>
internal sealed record JellyfinLibrary(string Name, string CollectionType, string Path);
