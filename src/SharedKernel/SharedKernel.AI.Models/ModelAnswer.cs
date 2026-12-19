using System.Net.Http.Headers;
using System.Text.Json;

namespace SharedKernel.AI.Models;

/// <summary>A successful answer of a provider.</summary>
/// <param name="Body">The JSON.</param>
/// <param name="Headers">The headers.</param>
internal sealed record ModelAnswer(JsonElement Body, HttpResponseHeaders Headers);
