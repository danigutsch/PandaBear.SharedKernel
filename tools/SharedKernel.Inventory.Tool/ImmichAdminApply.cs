using System.CommandLine;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Writes the differences of a plan: the name, the roles and the settings merged into the live document, never replacing it.</summary>
internal static class ImmichAdminApply
{
    /// <summary>Applies the plan with the session that <paramref name="api"/> holds, and prints one line per change.</summary>
    public static async Task Run(InvocationConfiguration io, ImmichApi api, ImmichSite site, string? clientSecret, ImmichAdminState state, ImmichAdminPlan plan, CancellationToken ct)
    {
        var admin = site.Admin!;
        if (plan.Rename)
        {
            await api.Send(HttpMethod.Put, "users/me", new JsonObject { ["name"] = admin.Name }, ct).ConfigureAwait(false);
            await io.Output.WriteLineAsync("CHANGED administrator display name".AsMemory(), ct).ConfigureAwait(false);
        }

        foreach (var user in plan.Promotions)
        {
            await api.Send(HttpMethod.Put, "admin/users/" + Uri.EscapeDataString(user.Id), new JsonObject { ["isAdmin"] = true }, ct).ConfigureAwait(false);
            await io.Output.WriteLineAsync($"CHANGED {ForgejoOutputText.Clean(user.Email)} -> Immich administrator".AsMemory(), ct).ConfigureAwait(false);
        }

        if (plan.NeedsConfigWrite)
        {
            // WHY: Merged, never replaced: Immich rebuilds a whole section from a PUT, and the live sections carry keys that the declaration does not mention.
            var merged = ImmichSettingsDiff.Merge(state.Config, ImmichAdminPlan.Want(site));
            if (clientSecret is not null)
            {
                var oauth = merged["oauth"] as JsonObject ?? new JsonObject();
                oauth["clientSecret"] = clientSecret;
                merged["oauth"] = oauth;
            }

            await api.Send(HttpMethod.Put, "system-config", merged, ct).ConfigureAwait(false);
            await io.Output.WriteLineAsync($"CHANGED settings ({plan.Settings.Count + (plan.SecretDiffers ? 1 : 0)} value(s))".AsMemory(), ct).ConfigureAwait(false);
        }
    }
}
