using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>What one ntfy server answered to one read, with the status zero for no answer.</summary>
/// <param name="Status">The HTTP status, or zero when the server did not answer within the deadline or the connection failed.</param>
/// <param name="Body">The bounded JSON object of a successful answer, or <see langword="null"/> when there was none or it was not a JSON object.</param>
internal sealed record NtfyAnswer(int Status, JsonObject? Body);
