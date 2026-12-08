using SharedKernel.Results;
using SharedKernel.Secrets;

namespace SharedKernel.InfrastructureInventory;

/// <summary>Declares administrative and owner access to a group of encrypted files.</summary>
/// <param name="Id">Identifier referenced by secret declarations.</param>
/// <param name="Shared">Whether files have shared custody and require at least two distinct admin recipients.</param>
/// <param name="Admins">Public age recipients held by administrators.</param>
/// <param name="Owners">Public age recipients for the owning person or host. Multiple owners imply shared custody.</param>
public sealed record InventoryRecipientGroup(string Id, bool Shared, IReadOnlyList<string> Admins, IReadOnlyList<string> Owners)
{
    /// <summary>Validates custody and returns the precise set expected in SOPS metadata.</summary>
    /// <param name="field">The collection location to use for diagnostics.</param>
    /// <returns>The allowed public recipients, or field errors without input values.</returns>
    public Result<AgeRecipientSet> ExpectedRecipients(string field = "recipientGroup")
    {
        var errors = new ValidationErrors();
        var admins = ParseRecipients(Admins, field + ".admins", errors);
        var owners = ParseRecipients(Owners, field + ".owners", errors);
        if ((Shared || owners.Count > 1) && admins.Count < 2)
        {
            errors.Add(field + ".admins", "Shared custody requires at least two distinct admin recipients.");
        }

        if (errors.HasErrors)
        {
            return errors.ToResult<AgeRecipientSet>();
        }

        return AgeRecipientSet.Create(admins.Union(owners), field);
    }

    private static HashSet<AgeRecipient> ParseRecipients(IReadOnlyList<string> values, string field, ValidationErrors errors)
    {
        HashSet<AgeRecipient> recipients = [];
        foreach (var value in values)
        {
            var parsed = AgeRecipient.Create(value, field);
            if (!parsed.TryGetValue(out var recipient))
            {
                errors.Add(parsed);
            }
            else if (!recipients.Add(recipient))
            {
                errors.Add(field, "A public recipient is listed more than once.");
            }
        }

        return recipients;
    }
}
