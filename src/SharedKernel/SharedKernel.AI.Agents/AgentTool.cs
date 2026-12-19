using System.Text.Json;
using Microsoft.Extensions.AI;

namespace SharedKernel.AI.Agents;

/// <summary>A tool of this package. Models often write <c>null</c> for an argument that they leave out, so it counts as missing.</summary>
/// <param name="tool">The tool.</param>
internal sealed class AgentTool(AIFunction tool) : DelegatingAIFunction(tool)
{
    /// <summary>Creates a tool. Its answers are text for the model, so they are passed on as they are instead of as JSON.</summary>
    /// <param name="tool">What it does.</param>
    /// <param name="name">The name.</param>
    /// <param name="description">What the model reads about it.</param>
    /// <returns>The tool.</returns>
    internal static AIFunction Create(Delegate tool, string name, string description) =>
        new AgentTool(AIFunctionFactory.Create(tool, new AIFunctionFactoryOptions { Name = name, Description = description, MarshalResult = static (result, _, _) => ValueTask.FromResult(result) }));

    /// <inheritdoc />
    protected override async ValueTask<object?> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        var present = arguments.Where(static argument => argument.Value is not (null or JsonElement { ValueKind: JsonValueKind.Null }));
        return await base.InvokeCoreAsync(new AIFunctionArguments(present.ToDictionary(StringComparer.Ordinal)) { Services = arguments.Services, Context = arguments.Context }, cancellationToken).ConfigureAwait(false);
    }
}
