using SharedKernel.Results;

namespace SharedKernel.Secrets;

public sealed partial class SecretsRepository
{
    /// <summary>Reviews the current creation rules and saves an explicit edit after validating the complete version-one policy.</summary>
    /// <param name="review">Receives the existing valid configuration as JSON. Return replacement JSON to save, or null to cancel.</param>
    /// <param name="cancellationToken">Cancels reading and save preparation.</param>
    /// <returns>Success for a saved edit, cancellation by the reviewer, or unchanged text. Refuses an invalid policy or competing change.</returns>
    /// <remarks>The configuration must already exist. Rule order is significant. This operation only updates the policy; existing encrypted documents keep their recipients.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="review"/> is null.</exception>
    public async Task<Result> EditCreationRules(Func<string, string?> review, CancellationToken cancellationToken) =>
        await CreationRuleEdit.Run(_root, review, cancellationToken).ConfigureAwait(false);
}
