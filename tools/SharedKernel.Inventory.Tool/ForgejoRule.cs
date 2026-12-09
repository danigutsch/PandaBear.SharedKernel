using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>The declared branch protection of one repository, and the repository settings the same declaration owns.</summary>
/// <param name="Repository">The <c>owner/name</c> of the repository.</param>
/// <param name="Branch">The protected branch, which must be the default branch of the repository.</param>
/// <param name="Contexts">Required status check contexts; each is a string that some commit status of the repository has reported.</param>
/// <param name="EnablePush">Whether pushing to the branch is allowed.</param>
/// <param name="RequiredApprovals">The number of approving reviews a merge needs.</param>
/// <param name="ApplyToAdmins">Whether the rule binds repository administrators; a declaration cannot turn it off.</param>
/// <param name="BlockOnOutdatedBranch">Whether a branch behind its base cannot merge.</param>
/// <param name="DismissStaleApprovals">Whether new commits dismiss earlier approvals.</param>
/// <param name="BlockOnRejectedReviews">Whether a rejecting review blocks the merge.</param>
/// <param name="RequireSignedCommits">Whether commits must be signed.</param>
/// <param name="DeleteBranchAfterMerge">The repository setting that deletes a merged pull request branch by default.</param>
internal sealed record ForgejoRule(string Repository, string Branch, IReadOnlyList<string> Contexts, bool EnablePush, int RequiredApprovals,
    bool ApplyToAdmins, bool BlockOnOutdatedBranch, bool DismissStaleApprovals, bool BlockOnRejectedReviews, bool RequireSignedCommits, bool DeleteBranchAfterMerge)
{
    /// <summary>Gets the branch protection fields the declaration owns, by their Forgejo API names. Other fields of a live rule are left alone.</summary>
    internal IReadOnlyDictionary<string, JsonNode> ManagedFields => new Dictionary<string, JsonNode>(StringComparer.Ordinal)
    {
        ["enable_push"] = EnablePush,
        ["enable_status_check"] = Contexts.Count > 0,
        ["status_check_contexts"] = new JsonArray([.. Contexts.Order(StringComparer.Ordinal).Select(static context => (JsonNode)context)]),
        ["required_approvals"] = RequiredApprovals,
        ["apply_to_admins"] = ApplyToAdmins,
        ["block_on_outdated_branch"] = BlockOnOutdatedBranch,
        ["dismiss_stale_approvals"] = DismissStaleApprovals,
        ["block_on_rejected_reviews"] = BlockOnRejectedReviews,
        ["require_signed_commits"] = RequireSignedCommits
    };

    /// <summary>Builds the request body that creates the rule or patches an existing one.</summary>
    /// <param name="creating">Whether the body names the branch, which only creation accepts.</param>
    internal JsonObject Payload(bool creating)
    {
        var body = new JsonObject();
        foreach (var (name, value) in ManagedFields)
        {
            body[name] = value.DeepClone();
        }

        if (creating)
        {
            body["branch_name"] = Branch;
            body["rule_name"] = Branch;
        }

        return body;
    }
}
