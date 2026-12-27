using System.Text.Json.Nodes;

namespace SharedKernel.Android;

/// <summary>One link that opens Obtainium.</summary>
/// <param name="Text">The link.</param>
/// <param name="Source">The normalized address that the link asks Obtainium to add, or <see langword="null"/>.</param>
/// <param name="Apps">The apps that the link asks Obtainium to import.</param>
internal sealed record ObtainiumLink(string Text, string? Source, IReadOnlyList<JsonObject> Apps);
