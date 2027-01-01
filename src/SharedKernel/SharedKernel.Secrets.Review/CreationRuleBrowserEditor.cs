using SharedKernel.Processes;
using SharedKernel.Terminal.Gui;

namespace SharedKernel.Secrets.Review;

/// <summary>Lets the operator review and explicitly save the existing repository's ordered creation rules.</summary>
internal static class CreationRuleBrowserEditor
{
    /// <summary>Runs a policy text editor; null from the editor leaves the policy unchanged.</summary>
    public static async Task<int> Run(SecretsRepository repository, Func<string, string, string?> reviewText, TextWriter error, CancellationToken ct)
    {
        var result = await repository.EditCreationRules(
            text => reviewText("Edit creation rules • first match wins", text), ct).ConfigureAwait(false);
        if (result.IsSuccess)
        {
            return ToolExitCodes.Success;
        }

        string message = TerminalText.OneLine(result.ErrorDetails?.Detail ?? "The creation rules could not be edited.");
        await error.WriteLineAsync(message.AsMemory(), ct).ConfigureAwait(false);
        return ToolExitCodes.NoResult;
    }
}
