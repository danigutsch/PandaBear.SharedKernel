using System.Globalization;
using SharedKernel.ConfigurationFiles.Yaml;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>A merge that landed before its required checks were green and that someone has looked at, so the audit reports it without failing.</summary>
/// <param name="Repository">The <c>owner/name</c> of the repository.</param>
/// <param name="Pull">The number of the merged pull request.</param>
/// <param name="Reason">Why the merge is excused; a declaration may leave it out, as the legacy script did, and the audit then prints none.</param>
/// <param name="MergedAt">When the merge happened, as a record for the reader; the audit identifies a merge by repository and number only.</param>
internal sealed record ForgejoKnownOverride(string Repository, long Pull, string Reason, DateTimeOffset? MergedAt)
{
    /// <summary>Reads the <c>knownOverrides</c> list of the <c>protection</c> section.</summary>
    /// <exception cref="FormatException">An entry is incomplete, has an unknown key, a bad value or repeats a pull request.</exception>
    internal static IReadOnlyList<ForgejoKnownOverride> Read(YamlValue node)
    {
        var entries = new List<ForgejoKnownOverride>();
        foreach (var item in Items(node))
        {
            var fields = Fields(item, ["repo", "pull"], ["reason", "mergedAt"]);
            var pull = Count(fields["pull"], int.MaxValue);
            if (pull == 0)
            {
                throw new FormatException("A known override needs a pull request number.");
            }

            var merged = default(DateTimeOffset?);
            if (fields.TryGetValue("mergedAt", out var stamp))
            {
                merged = DateTimeOffset.TryParse(Text(stamp), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed)
                    ? parsed
                    : throw new FormatException("A known override's mergedAt is not a timestamp.");
            }

            entries.Add(new(ForgejoSite.RepositoryName(fields["repo"]), pull, fields.TryGetValue("reason", out var reason) ? ForgejoSite.Bounded(reason, "A known override's reason is invalid.") : string.Empty, merged));
        }

        if (entries.Select(static entry => (entry.Repository, entry.Pull)).Distinct().Count() != entries.Count)
        {
            throw new FormatException("A known override is listed twice.");
        }

        return entries;
    }
}
