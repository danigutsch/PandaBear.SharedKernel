using System.Globalization;
using SharedKernel.Results;
using SharedKernel.Secrets;

namespace SharedKernel.InfrastructureInventory;

/// <summary>Validates authenticated rest-server accounts.</summary>
internal static class RestServerValidation
{
    /// <summary>Checks account names, verifier selectors and the declared HTTP listener.</summary>
    internal static void Validate(RestServerService service, InventoryHost? host, IReadOnlyList<InventorySecret> secrets, HashSet<string> ids,
        HashSet<(string Host, int Port)> listeners, string field, ValidationErrors errors)
    {
        if (service.Http is { } http)
        {
            ServiceValidation.ValidateListener(http.Network, http.Port, host, listeners, field + ".httpNetwork", field + ".httpPort", errors);
        }

        if (service.Accounts.Count == 0)
        {
            errors.Add(field + ".accounts", "Declare at least one authenticated backup account.");
        }

        HashSet<string> usernames = new(StringComparer.Ordinal);
        HashSet<string> selectors = new(StringComparer.Ordinal);
        for (var index = 0; index < service.Accounts.Count; index++)
        {
            var account = service.Accounts[index];
            var path = string.Create(CultureInfo.InvariantCulture, $"{field}.accounts[{index}]");
            if (!ServiceValidation.Name(account.Username) || !usernames.Add(account.Username))
            {
                errors.Add(path + ".username", "Supply a unique lowercase repository namespace without path separators.");
            }

            if (!ServiceValidation.Name(account.Hash.Parameter) || !ids.Add(account.Hash.Parameter))
            {
                errors.Add(path + ".hashParameter", "Supply a unique resource name for the bcrypt verifier parameter.");
            }

            var reference = SecretRef.Create(account.Hash.Secret);
            if (reference.IsFailure || !secrets.Any(secret => secret.Path == reference.Value.File.Value) || !selectors.Add(account.Hash.Secret))
            {
                errors.Add(path + ".hashSecret", "Select a separate bcrypt verifier from a declared encrypted file for each account.");
            }
        }
    }
}
