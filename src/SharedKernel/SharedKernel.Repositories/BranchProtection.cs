namespace SharedKernel.Repositories;

/// <summary>What a change needs before it reaches the default branch of a repository.</summary>
/// <param name="RequiredChecks">The names of the checks that have to succeed, as the forge shows them, such as <c>Validate / Build</c>.</param>
/// <param name="RequiredApprovals">The number of approving reviews, from 0 to 10.</param>
public sealed record BranchProtection(IReadOnlyList<string> RequiredChecks, int RequiredApprovals = 0)
{
    private const int MaxApprovals = 10;
    private const int MaxNameLength = 255;

    /// <summary>Reads the <c>branchProtection</c> section of the consumer configuration.</summary>
    /// <param name="rootPath">The repository root that holds the consumer configuration.</param>
    /// <param name="ct">The token that cancels the operation.</param>
    /// <returns>The validated section.</returns>
    /// <exception cref="InvalidOperationException">The configuration is invalid or has no such section.</exception>
    public static async Task<BranchProtection> Read(string rootPath, CancellationToken ct)
    {
        var configuration = await ConsumerConfigurationFile.Read(rootPath, ct).ConfigureAwait(false);
        return configuration.BranchProtection
            ?? throw new InvalidOperationException($"{ConsumerConfigurationFile.RelativePath} has no branchProtection section.");
    }

    /// <summary>Returns what is wrong with the section, or <see langword="null"/>.</summary>
    internal string? FindError()
    {
        if (RequiredChecks.Count == 0)
        {
            return "$.branchProtection.requiredChecks must name at least one check.";
        }

        if (RequiredChecks.Any(static name => string.IsNullOrWhiteSpace(name) || name.Length > MaxNameLength || name != name.Trim() || name.Any(char.IsControl)))
        {
            return "$.branchProtection.requiredChecks must have names of 1 to 255 characters without control characters or surrounding white space.";
        }

        if (RequiredChecks.Distinct(StringComparer.Ordinal).Count() != RequiredChecks.Count)
        {
            return "$.branchProtection.requiredChecks repeats a check.";
        }

        return RequiredApprovals is < 0 or > MaxApprovals ? "$.branchProtection.requiredApprovals must be from 0 to 10." : null;
    }
}
