using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the items of one collection and writes the changes of a plan.</summary>
internal static class VaultwardenItems
{
    /// <summary>Reads and decrypts the items that the collection holds. Items that the organization key cannot open belong to someone else and are skipped.</summary>
    /// <param name="api">The signed-in client.</param>
    /// <param name="organization">The organization and its key.</param>
    /// <param name="collectionId">The collection id, or <see langword="null"/> when the collection does not exist yet.</param>
    /// <param name="ct">Cancels the request.</param>
    /// <exception cref="InvalidDataException">The list is malformed.</exception>
    internal static async Task<List<VaultwardenCipher>> Read(VaultwardenApi api, VaultwardenOrganization organization, string? collectionId, CancellationToken ct)
    {
        var live = new List<VaultwardenCipher>();
        if (collectionId is null)
        {
            return live;
        }

        var answer = await api.Send(HttpMethod.Get, $"api/ciphers/organization-details?organizationId={organization.Id}", null, ct).ConfigureAwait(false) as JsonObject;
        foreach (var raw in (answer?["data"] as JsonArray ?? throw new InvalidDataException("The item list is malformed.")).OfType<JsonObject>())
        {
            if (raw["deletedDate"] is not null || !(raw["collectionIds"] as JsonArray ?? []).Any(id => id?.GetValue<string>() == collectionId))
            {
                continue;
            }

            if (VaultwardenCipherReader.Read(raw, organization.Key) is { } cipher)
            {
                live.Add(cipher);
            }
        }

        return live;
    }

    /// <summary>Writes every change of the plan. Nothing is deleted: a replaced item moves to the trash, where a person can restore it.</summary>
    /// <param name="api">The signed-in client.</param>
    /// <param name="organization">The organization and its key.</param>
    /// <param name="userId">The writing account.</param>
    /// <param name="collectionId">The collection id.</param>
    /// <param name="plan">The plan.</param>
    /// <param name="values">The decrypted value of each item, by item name.</param>
    /// <param name="ct">Cancels the requests.</param>
    internal static async Task Write(VaultwardenApi api, VaultwardenOrganization organization, string userId, string collectionId, VaultwardenPlan plan, IReadOnlyDictionary<string, string> values, CancellationToken ct)
    {
        foreach (var change in plan.Changes.Where(static change => change.Action != VaultwardenAction.Unchanged))
        {
            var item = change.Item;
            if (change.Action == VaultwardenAction.Update)
            {
                var merged = VaultwardenCipherWriter.Merge(change.Live!, item, values[item.Name], userId);
                await api.Send(HttpMethod.Put, $"api/ciphers/{change.Live!.Id}/admin", merged, ct).ConfigureAwait(false);
                continue;
            }

            if (change.Action == VaultwardenAction.Replace)
            {
                await api.Send(HttpMethod.Put, $"api/ciphers/{change.Live!.Id}/delete-admin", null, ct).ConfigureAwait(false);
            }

            var body = new JsonObject
            {
                ["cipher"] = VaultwardenCipherWriter.Create(item, values[item.Name], organization.Id, userId, organization.Key),
                ["collectionIds"] = new JsonArray(collectionId)
            };
            await api.Send(HttpMethod.Post, "api/ciphers/create", body, ct).ConfigureAwait(false);
        }
    }
}
