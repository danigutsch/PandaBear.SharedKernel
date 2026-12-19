using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.AI;

namespace SharedKernel.AI.Models;

/// <summary>Writes requests and reads answers in one <see cref="ModelFormat"/>.</summary>
internal interface IModelProtocol
{
    /// <summary>Gets where requests go, relative to the address of the provider.</summary>
    string Path { get; }

    /// <summary>Writes a request.</summary>
    /// <exception cref="NotSupportedException">The request holds something that the format cannot carry.</exception>
    JsonObject Write(ModelCall call);

    /// <summary>Reads an answer.</summary>
    /// <exception cref="ModelRequestException">The answer reports a failure or does not follow the format.</exception>
    ChatResponse Read(ModelCall call, JsonElement body);
}
