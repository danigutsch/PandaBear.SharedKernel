using SharedKernel.Forgejo;
using SharedKernel.Results;

namespace SharedKernel.InfrastructureInventory;

/// <summary>Validates Forgejo placement, endpoints and backup contracts.</summary>
internal static class ForgejoValidation
{
    /// <summary>Checks the archive recipients, independent credential and repository path.</summary>
    internal static void ValidateBackup(ForgejoBackupPolicy? policy, Inventory inventory, string field, ValidationErrors errors)
    {
        if (policy is null)
        {
            return;
        }

        if (!inventory.RecipientGroups.Any(group => group.Id == policy.RecipientGroup))
        {
            errors.Add(field + ".recipientGroup", "Expected a declared archive recipient group.");
        }

        if (!ForgejoRepositoryName.TryParse(policy.Repository, out _, out _))
        {
            errors.Add(field + ".repository", "Expected a repository in owner/name form.");
        }

        if (policy.Path.Length > 4096 || policy.Path.Split('/').Any(part => part is "" or "." or ".."
            || part.Any(ch => char.IsControl(ch) || ch == '\\')))
        {
            errors.Add(field + ".path", "Expected a relative Git file path.");
        }

        ServiceValidation.ValidateSecret(policy.TokenSecret, inventory.Secrets, field + ".tokenSecret", errors);
        if (inventory.Services.OfType<PostgresService>().Any(database => database.PasswordSecret == policy.TokenSecret))
        {
            errors.Add(field + ".tokenSecret", "The private API readback requires a credential separate from database passwords.");
        }
    }

    /// <summary>Checks the database, HTTP and SSH bindings.</summary>
    internal static void Validate(
        ForgejoService service, InventoryHost? host, IReadOnlyList<InventoryService> services, HashSet<string> databaseConsumers,
        HashSet<(string Host, int Port)> listeners, string field, ValidationErrors errors)
    {
        ServiceValidation.ValidateDatabaseConsumer(service, service.Database, services, databaseConsumers, field, errors);

        if (service.ExternalUrl is { } externalUrl && !ServiceValidation.PublicHttpUrl(externalUrl))
        {
            errors.Add(field + ".externalUrl", "Expected a public HTTP or HTTPS base URL without credentials, query, fragment or substitutions.");
        }

        ServiceValidation.ValidateListener(service.HttpNetwork, service.HttpPort, host, listeners, field + ".httpNetwork", field + ".httpPort", errors);
        if (service.Ssh is { } ssh)
        {
            if (Uri.CheckHostName(ssh.Host) == UriHostNameType.Unknown)
            {
                errors.Add(field + ".ssh.host", "Expected a DNS name or IP address.");
            }

            ServiceValidation.ValidateListener(ssh.Network, ssh.Port, host, listeners, field + ".ssh.network", field + ".ssh.port", errors);
        }
    }
}
