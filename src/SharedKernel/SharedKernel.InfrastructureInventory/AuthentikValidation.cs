using System.Globalization;
using System.Net.Mail;
using SharedKernel.IO;
using SharedKernel.Results;

namespace SharedKernel.InfrastructureInventory;

/// <summary>Validates identity commissioning credentials, native inputs and client registration.</summary>
internal static class AuthentikValidation
{
    /// <summary>Validates the dedicated names and identity policy for a selected host.</summary>
    internal static void Validate(AuthentikService service, IReadOnlyList<InventorySecret> secrets, HashSet<string> ids, string field, ValidationErrors errors)
    {
        if (!ids.Add(service.Id + "-worker") || (service.StandbySystemIdentifier is not null && !ids.Add(service.Id + "-cache")))
        {
            errors.Add(field + ".id", "The server, worker and any standby cache require distinct resource names.");
        }

        if (service.StandbySystemIdentifier is { } system && (!ulong.TryParse(system, NumberStyles.None, CultureInfo.InvariantCulture, out var identifier)
            || identifier == 0 || identifier.ToString(CultureInfo.InvariantCulture) != system))
        {
            errors.Add(field + ".standby.systemIdentifier", "Supply the independently observed decimal PostgreSQL system identifier.");
        }

        if (!ServiceValidation.PublicHttpUrl(service.ExternalUrl) || service.ExternalUrl.AbsolutePath != "/" || (service.ExternalUrl.Scheme != "https" && !service.ExternalUrl.IsLoopback))
        {
            errors.Add(field + ".externalUrl", "Supply the public HTTPS origin or a loopback test origin.");
        }

        var identity = service.Identity;
        if (!MailAddress.TryCreate(identity.AdminEmail, out var email) || email.Address != identity.AdminEmail)
        {
            errors.Add(field + ".adminEmail", "Supply the local operator email address.");
        }

        if (identity.AdminUsername.Length is < 1 or > 150 || identity.AdminUsername.Any(static ch => char.IsWhiteSpace(ch) || char.IsControl(ch)))
        {
            errors.Add(field + ".adminUsername", "Supply the operator username that owns the API token.");
        }

        ServiceValidation.ValidatePassword(identity.SigningKey, secrets, ids, field + ".signingKey", errors);
        ValidateIdentityBindings(identity, secrets, ids, field, errors);
        ValidateIdentityInputs(identity, field, errors);
    }

    private static void ValidateIdentityBindings(AuthentikConfiguration identity, IReadOnlyList<InventorySecret> secrets, HashSet<string> ids, string field, ValidationErrors errors)
    {
        HashSet<string> variables = new(StringComparer.Ordinal) { "AK_ADMIN_EMAIL" };
        HashSet<string> selectors = new(StringComparer.Ordinal) { identity.SigningKey.Secret };
        foreach (var binding in identity.Bindings)
        {
            if (!binding.Variable.StartsWith("AK_", StringComparison.Ordinal) || binding.Variable.Length is < 4 or > 96
                || !binding.Variable.All(ch => char.IsAsciiLetterUpper(ch) || char.IsAsciiDigit(ch) || ch == '_')
                || !variables.Add(binding.Variable) || !selectors.Add(binding.Password.Secret))
            {
                errors.Add(field + ".bindings", "Supply distinct AK_ variable names and distinct credential selectors.");
            }

            ServiceValidation.ValidatePassword(binding.Password, secrets, ids, field + ".bindings", errors);
        }

        if (!variables.Contains("AK_ADMIN_PASSWORD") || !variables.Contains("AK_ADMIN_TOKEN"))
        {
            errors.Add(field + ".bindings", "Declare an operator password and an independent API token for bootstrap.");
        }
    }

    private static void ValidateIdentityInputs(AuthentikConfiguration identity, string field, ValidationErrors errors)
    {
        HashSet<string> files = new(StringComparer.OrdinalIgnoreCase);
        if (identity.Blueprints.Count is < 1 or > 128 || identity.Blueprints.Any(file => !ValidBlueprint(file) || !files.Add(Path.GetFileName(file.Path))))
        {
            errors.Add(field + ".blueprints", "Declare reviewed YAML files under unique filenames with their SHA-256 digests.");
        }

        HashSet<string> slugs = new(StringComparer.Ordinal);
        HashSet<string> clients = new(StringComparer.Ordinal);
        foreach (var app in identity.Applications)
        {
            if (!ServiceValidation.Name(app.Slug) || !slugs.Add(app.Slug) || !ServiceValidation.Name(app.ClientId) || !clients.Add(app.ClientId)
                || !ServiceValidation.PublicHttpUrl(app.RedirectUri) || app.RedirectUri.Scheme != "https")
            {
                errors.Add(field + ".applications", "Supply distinct client IDs, application slugs and exact HTTPS callback URLs.");
            }
        }

        if (identity.Applications.Count == 0)
        {
            errors.Add(field + ".applications", "Declare an OIDC relying party to verify the identity provider.");
        }
    }

    private static bool ValidBlueprint(AuthentikBlueprint file) => RepositoryPath.IsValid(file.Path)
        && file.Path.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '/' or '-' or '_' or '.') && Path.GetExtension(file.Path) is ".yaml" or ".yml"
        && file.Sha256 is { Length: 64 } && file.Sha256.All(char.IsAsciiHexDigit);
}
