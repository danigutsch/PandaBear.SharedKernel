using System.Text.Json.Nodes;

namespace SharedKernel.Workstation;

/// <summary>The source of a <c>json-settings</c> file.</summary>
/// <param name="Set">The members that get their value. An object is not replaced: its members are set in turn.</param>
/// <param name="Add">The lists that get the entries that they lack.</param>
internal sealed record JsonSettingsDocument(JsonObject? Set = null, JsonObject? Add = null);
