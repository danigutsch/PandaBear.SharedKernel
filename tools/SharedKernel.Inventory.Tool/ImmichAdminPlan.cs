using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>What an administrator would change on an instance to make it match the declaration.</summary>
internal sealed class ImmichAdminPlan
{
    private ImmichAdminPlan(bool rename, IReadOnlyList<ImmichUser> promotions, IReadOnlyList<string> settings, bool secret)
    {
        Rename = rename;
        Promotions = promotions;
        Settings = settings;
        SecretDiffers = secret;
    }

    /// <summary>Gets whether the administrator's display name differs.</summary>
    internal bool Rename { get; }

    /// <summary>Gets the declared people whose account exists and does not yet hold the administrator role.</summary>
    internal IReadOnlyList<ImmichUser> Promotions { get; }

    /// <summary>Gets one line per declared setting that differs.</summary>
    internal IReadOnlyList<string> Settings { get; }

    /// <summary>Gets whether the stored OAuth client secret differs from the declared one.</summary>
    internal bool SecretDiffers { get; }

    /// <summary>Gets whether the settings need to be written.</summary>
    internal bool NeedsConfigWrite => Settings.Count > 0 || SecretDiffers;

    /// <summary>Gets whether the instance already matches.</summary>
    internal bool IsEmpty => !Rename && Promotions.Count == 0 && !NeedsConfigWrite;

    /// <summary>Compares the declaration with what was read; an account that has not signed in yet is not drift, because accounts appear on first login.</summary>
    internal static ImmichAdminPlan Create(ImmichSite site, string? clientSecret, ImmichAdminState state)
    {
        var admin = site.Admin!;
        var promote = state.Users.Where(user => admin.Admins.Contains(user.Email, StringComparer.OrdinalIgnoreCase) && !user.IsAdmin).ToArray();
        var secretDiffers = clientSecret is not null && !string.Equals(StoredSecret(state.Config), clientSecret, StringComparison.Ordinal);
        return new(state.Name != admin.Name, promote, ImmichSettingsDiff.Drift(state.Config, Want(site)), secretDiffers);
    }

    private static string? StoredSecret(JsonObject config)
        => (config["oauth"] as JsonObject)?["clientSecret"] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;

    /// <summary>Gets the declared settings plus the one value that is structural rather than site policy: the local sign-in form stays on for the break-glass administrator.</summary>
    internal static JsonObject Want(ImmichSite site)
    {
        var want = (JsonObject)site.Settings.Want.DeepClone();
        var login = want["passwordLogin"] as JsonObject ?? new JsonObject();
        login["enabled"] = true;
        want["passwordLogin"] = login;
        return want;
    }

    /// <summary>Lists the differences, each as a line that starts with <paramref name="label"/>, and never a credential.</summary>
    internal IEnumerable<string> Lines(string label, ImmichAdminDeclaration admin)
    {
        if (Rename)
        {
            yield return $"{label} administrator display name should be {ForgejoOutputText.Clean(admin.Name)}";
        }

        foreach (var user in Promotions)
        {
            yield return $"{label} {ForgejoOutputText.Clean(user.Email)}: not an Immich administrator";
        }

        foreach (var line in Settings)
        {
            yield return $"{label} {line}";
        }

        if (SecretDiffers)
        {
            yield return $"{label} oauth.clientSecret: does not match the declared secret";
        }
    }
}
