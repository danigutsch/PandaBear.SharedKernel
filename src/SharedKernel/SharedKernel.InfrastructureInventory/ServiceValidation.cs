using System.Globalization;
using SharedKernel.Forgejo;
using SharedKernel.PostgreSql;
using SharedKernel.Results;
using SharedKernel.Secrets;

namespace SharedKernel.InfrastructureInventory;

/// <summary>Checks placement, dependency order, storage isolation, secret parameter references and port ownership.</summary>
internal static partial class ServiceValidation
{
    /// <summary>Validates service declarations before any platform provider reads them.</summary>
    internal static void Validate(Inventory inventory, Dictionary<string, int> hosts, ValidationErrors errors)
    {
        var services = inventory.Services;
        ValidateSyncthingIdentities(services, errors);
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "compose" };
        var databaseConsumers = new HashSet<string>(StringComparer.Ordinal);
        var listeners = new HashSet<(string Host, int Port)>();
        for (var index = 0; index < services.Count; index++)
        {
            var service = services[index];
            var field = string.Create(CultureInfo.InvariantCulture, $"services[{index}]");
            var host = ValidatePlacement(service, hosts, inventory.Hosts, ids, field, errors);
            ValidateStorage(services, index, field, errors);
            TelemetryValidation.ValidateNetworks(service, host, field, errors);
            switch (service)
            {
                case PostgresService postgres:
                    ValidateDatabase(postgres, inventory.Secrets, field, ids, errors);
                    break;
                case ForgejoService forgejo:
                    ValidateBackup(forgejo.Backup, inventory, field + ".backup", errors);
                    ValidateForgejo(forgejo, host, services, databaseConsumers, listeners, field, errors);
                    break;
                case AuthentikService identity:
                    ValidateDatabaseConsumer(identity, identity.Database, services, databaseConsumers, field, errors);
                    ValidateListener(identity.Http.Network, identity.Http.Port, host, listeners, field + ".httpNetwork", field + ".httpPort", errors);
                    AuthentikValidation.Validate(identity, inventory.Secrets, ids, field, errors);
                    break;
                case PaperlessService archive:
                    ValidateListener(archive.Http.Network, archive.Http.Port, host, listeners, field + ".httpNetwork", field + ".httpPort", errors);
                    archive.Validate(inventory, ids, field, errors);
                    break;
                case RestServerService rest:
                    ValidateRestServer(rest, host, inventory.Secrets, ids, listeners, field, errors);
                    break;
                case SyncthingService sync:
                    ValidateSyncthing(sync, host, inventory, ids, listeners, field, errors);
                    break;
                case VictoriaMetricsService metrics:
                    ValidateTelemetry(metrics.RetentionDays, metrics.Http, host, listeners, field, errors);
                    if (metrics.Scrape is { } scrape)
                    {
                        MetricsScrapeValidation.Validate(scrape, field + ".scrape", errors);
                        foreach (var credential in scrape.Credentials)
                        {
                            ValidatePassword(credential.Password, inventory.Secrets, ids, field + ".scrape.credentials", errors);
                        }
                    }
                    break;
                case VictoriaLogsService logs:
                    ValidateTelemetry(logs.RetentionDays, logs.Http, host, listeners, field, errors);
                    TelemetryValidation.ValidateLogs(logs, field, errors);
                    ValidatePassword(logs.Password, inventory.Secrets, ids, field, errors);

                    break;
                default:
                    Report(errors, field + ".type", "The service type has no supported provider.");
                    break;
            }
        }
    }

    private static InventoryHost? ValidatePlacement(InventoryService service, Dictionary<string, int> hosts, IReadOnlyList<InventoryHost> siteHosts,
        HashSet<string> ids, string field, ValidationErrors errors)
    {
        if (!Name(service.Id) || !ids.Add(service.Id))
        {
            Report(errors, field + ".id", "Expected a unique lower-case resource name.");
        }

        var host = hosts.TryGetValue(service.Host, out var hostIndex) ? siteHosts[hostIndex] : null;
        if (host is null)
        {
            Report(errors, field + ".host", "The service host is undeclared.");
        }

        return host;
    }

    private static void ValidateTelemetry(int days, ServiceHttpEndpoint? http, InventoryHost? host, HashSet<(string Host, int Port)> listeners, string field, ValidationErrors errors)
    {
        if (days < 1)
        {
            Report(errors, field + ".retentionDays", "The retention period must be at least one day.");
        }

        if (http is not null)
        {
            ValidateListener(http.Network, http.Port, host, listeners, field + ".httpNetwork", field + ".httpPort", errors);
        }
    }

    private static void ValidateBackup(ForgejoBackupPolicy? policy, Inventory inventory, string field, ValidationErrors errors)
    {
        if (policy is null)
        {
            return;
        }

        if (!inventory.RecipientGroups.Any(group => group.Id == policy.RecipientGroup))
        {
            Report(errors, field + ".recipientGroup", "Expected a declared archive recipient group.");
        }

        if (!ForgejoRepositoryName.TryParse(policy.Repository, out _, out _))
        {
            Report(errors, field + ".repository", "Expected a repository in owner/name form.");
        }

        if (policy.Path.Length > 4096 || policy.Path.Split('/').Any(part => part is "" or "." or ".."
            || part.Any(ch => char.IsControl(ch) || ch == '\\')))
        {
            Report(errors, field + ".path", "Expected a relative Git file path.");
        }

        ValidateSecret(policy.TokenSecret, inventory.Secrets, field + ".tokenSecret", errors);
        if (inventory.Services.OfType<PostgresService>().Any(database => database.PasswordSecret == policy.TokenSecret))
        {
            Report(errors, field + ".tokenSecret", "The private API readback requires a credential separate from database passwords.");
        }
    }

    private static void ValidateForgejo(
        ForgejoService service, InventoryHost? host, IReadOnlyList<InventoryService> services, HashSet<string> databaseConsumers,
        HashSet<(string Host, int Port)> listeners, string field, ValidationErrors errors)
    {
        ValidateDatabaseConsumer(service, service.Database, services, databaseConsumers, field, errors);

        if (service.ExternalUrl is { } externalUrl && !PublicHttpUrl(externalUrl))
        {
            Report(errors, field + ".externalUrl", "Expected a public HTTP or HTTPS base URL without credentials, query, fragment or substitutions.");
        }

        ValidateListener(service.HttpNetwork, service.HttpPort, host, listeners, field + ".httpNetwork", field + ".httpPort", errors);
        if (service.Ssh is { } ssh)
        {
            if (Uri.CheckHostName(ssh.Host) == UriHostNameType.Unknown)
            {
                Report(errors, field + ".ssh.host", "Expected a DNS name or IP address.");
            }

            ValidateListener(ssh.Network, ssh.Port, host, listeners, field + ".ssh.network", field + ".ssh.port", errors);
        }
    }

    private static void ValidateDatabaseConsumer(InventoryService service, string database, IReadOnlyList<InventoryService> services, HashSet<string> consumers,
        string field, ValidationErrors errors)
    {
        if (!services.OfType<PostgresService>().Any(db => db.Id == database && db.Host == service.Host)
            || !consumers.Add(database))
        {
            Report(errors, field + ".database", "Expected a dedicated PostgreSQL service on the same host.");
        }
    }

    /// <summary>Checks an absolute HTTP endpoint used in native published configuration.</summary>
    internal static bool PublicHttpUrl(Uri uri) => uri.IsAbsoluteUri
        && uri.IsWellFormedOriginalString() && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
        && uri.Host.Length > 0 && uri.Port > 0 && uri.UserInfo.Length == 0
        && !uri.OriginalString.Any(ch => ch is '$' or '?' or '#' || char.IsWhiteSpace(ch) || char.IsControl(ch));

    private static void ValidateListener(
        string network, int port, InventoryHost? host, HashSet<(string Host, int Port)> listeners,
        string networkField, string portField, ValidationErrors errors)
    {
        if (host is not null && host.Addresses.Count(address => address.NetworkId == network) != 1)
        {
            Report(errors, networkField, "The host must have exactly one address on the endpoint network.");
        }

        if (port is < 1 or > 65535 || (host is not null && !listeners.Add((host.Id, port))))
        {
            Report(errors, portField, "Expected a unique TCP port on the service host.");
        }
    }

    private static void ValidateDatabase(PostgresService service, IReadOnlyList<InventorySecret> secrets, string field, HashSet<string> ids, ValidationErrors errors)
    {
        if (!PostgreSqlIdentifier.IsUnquoted(service.DatabaseName))
        {
            Report(errors, field + ".databaseName", "Expected a PostgreSQL identifier.");
        }

        ValidateSecret(service.PasswordSecret, secrets, field + ".passwordSecret", errors);

        if (!ids.Add(service.Id + "-db") || !Name(service.PasswordParameter) || !ids.Add(service.PasswordParameter))
        {
            Report(errors, field + ".passwordParameter", "Database resources and secret parameters require unique resource names.");
        }
    }

    /// <summary>Reserves the parameter and verifies the site's declared encrypted file for a credential.</summary>
    internal static void ValidatePassword(ServicePassword binding, IReadOnlyList<InventorySecret> secrets, HashSet<string> ids, string field, ValidationErrors errors)
    {
        ValidateSecret(binding.Secret, secrets, field + ".passwordSecret", errors);
        if (!Name(binding.Parameter) || !ids.Add(binding.Parameter))
        {
            Report(errors, field + ".passwordParameter", "The password parameter requires a unique resource name.");
        }
    }

    /// <summary>Checks an encrypted file selector without adding a deployment parameter.</summary>
    internal static void ValidateSecret(string value, IReadOnlyList<InventorySecret> secrets, string field, ValidationErrors errors)
    {
        var reference = SecretRef.Create(value);
        if (!reference.IsSuccess || !secrets.Any(secret => secret.Path == reference.Value.File.Value))
        {
            Report(errors, field, "Expected a selector in a declared encrypted file.");
        }
    }

    private static void ValidateStorage(IReadOnlyList<InventoryService> services, int index, string field, ValidationErrors errors)
    {
        var service = services[index];
        var root = service.StorageRoot;
        if (!AbsoluteDirectory(root))
        {
            Report(errors, field + ".storageRoot", "Expected an absolute Linux directory with literal path segments.");
            return;
        }

        if (services.Take(index).Any(other => other.Host == service.Host && Overlaps(other.StorageRoot, root)))
        {
            Report(errors, field + ".storageRoot", "Service storage directories on the same host must be disjoint.");
        }
    }

    /// <summary>Checks a literal absolute Linux directory.</summary>
    internal static bool AbsoluteDirectory(string root) => root.StartsWith('/', StringComparison.Ordinal) && root.Split('/').Skip(1).All(part =>
        part is not ("" or "." or "..") && part.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_' or '.'));

    /// <summary>Checks whether two normalized storage directories intersect.</summary>
    internal static bool Overlaps(string left, string right) => left == right || left.StartsWith(right + "/", StringComparison.Ordinal) || right.StartsWith(left + "/", StringComparison.Ordinal);

    /// <summary>Checks a deterministic Aspire resource name.</summary>
    internal static bool Name(string value) => value.Length is > 0 and <= 48
        && value[0] is >= 'a' and <= 'z' && value[^1] != '-' && !value.Contains("--", StringComparison.Ordinal)
        && value.All(ch => ch is >= 'a' and <= 'z' or >= '0' and <= '9' or '-');

    private static void Report(ValidationErrors errors, string field, string message) =>
        errors.Add(Result.Invalid(detail: message, field: field, message: message));
}
