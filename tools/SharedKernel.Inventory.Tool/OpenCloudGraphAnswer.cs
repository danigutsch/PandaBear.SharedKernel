using System.Net;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>The status and the decoded JSON object of one authenticated graph request. Any status is an answer.</summary>
/// <param name="Status">The HTTP status.</param>
/// <param name="Body">The decoded body, which is <see langword="null"/> unless the status is 200 and the body is a JSON object.</param>
internal sealed record OpenCloudGraphAnswer(HttpStatusCode Status, JsonObject? Body);
