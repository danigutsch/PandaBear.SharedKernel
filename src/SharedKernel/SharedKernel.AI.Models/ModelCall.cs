using Microsoft.Extensions.AI;

namespace SharedKernel.AI.Models;

/// <summary>One request to one model.</summary>
/// <param name="Origin">Names the provider and the model, to tell whose sealed reasoning can go back.</param>
/// <param name="Model">The model.</param>
/// <param name="Messages">The conversation.</param>
/// <param name="Options">The tools, instructions and limits.</param>
internal sealed record ModelCall(string Origin, string Model, IReadOnlyList<ChatMessage> Messages, ChatOptions? Options);
