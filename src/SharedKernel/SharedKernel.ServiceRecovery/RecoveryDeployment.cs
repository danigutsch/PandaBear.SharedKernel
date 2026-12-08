using SharedKernel.InfrastructureInventory;
using SharedKernel.Secrets;

namespace SharedKernel.ServiceRecovery;

/// <summary>Identifies one deployment of a declared Forgejo and PostgreSQL service for recovery.</summary>
public sealed class RecoveryDeployment
{
    private RecoveryDeployment(ForgejoService forgejo, PostgresService postgres, AgeRecipientSet recipients, string project, string composeFile, string? context)
    {
        Forgejo = forgejo;
        Postgres = postgres;
        Recipients = recipients;
        Project = project;
        ComposeFile = composeFile;
        Context = context;
    }

    /// <summary>Gets the site-declared Forgejo service.</summary>
    internal ForgejoService Forgejo { get; }
    /// <summary>Gets its dedicated database service.</summary>
    internal PostgresService Postgres { get; }
    /// <summary>Gets the public archive recipients.</summary>
    internal AgeRecipientSet Recipients { get; }
    /// <summary>Gets the verified private readback policy.</summary>
    internal ForgejoBackupPolicy Backup => Forgejo.Backup!;
    /// <summary>Gets the stable Compose project name.</summary>
    internal string Project { get; }
    /// <summary>Gets the absolute reviewed Compose file path.</summary>
    internal string ComposeFile { get; }
    /// <summary>Gets the selected native Docker context.</summary>
    internal string? Context { get; }

    /// <summary>Selects one backed-up service on the given host and validates its Compose identity.</summary>
    /// <param name="inventory">The validated site inventory.</param>
    /// <param name="host">Declared host ID.</param>
    /// <param name="service">Declared Forgejo service ID.</param>
    /// <param name="project">Stable Compose project name used to deploy the selected site.</param>
    /// <param name="composeFile">Absolute path to the reviewed Compose artifact.</param>
    /// <param name="context">Optional preconfigured native Docker context for this deployment.</param>
    /// <returns>The deployment selected from the site and its independent custody policy.</returns>
    /// <exception cref="ArgumentNullException">The inventory is null.</exception>
    /// <exception cref="ArgumentException">The deployment, project, native context or site policy is invalid.</exception>
    public static RecoveryDeployment Select(Inventory inventory, string host, string service, string project, string composeFile, string? context = null)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        if (InventoryValidator.Validate(inventory).IsFailure || !ProjectName(project) || !Path.IsPathFullyQualified(composeFile) || !File.Exists(composeFile)
            || (context is not null && !ProjectName(context)))
        {
            throw new ArgumentException("Expected a validated inventory, stable project, Compose file and optional Docker context.");
        }

        var managed = inventory.Hosts.SingleOrDefault(item => item.Id == host)?.Management;
        if (managed is not null && managed.Project != project)
        {
            throw new ArgumentException("The selected Compose project differs from the host management declaration.");
        }

        var forgejo = inventory.Services.OfType<ForgejoService>().SingleOrDefault(item => item.Id == service && item.Host == host);
        if (forgejo?.Backup is not { } backup)
        {
            throw new ArgumentException("The selected host and service require a declared backup policy.");
        }

        var database = inventory.Services.OfType<PostgresService>().Single(item => item.Id == forgejo.Database && item.Host == host);
        var group = inventory.RecipientGroups.Single(item => item.Id == backup.RecipientGroup);
        var recipients = AgeRecipientSet.Create(group.Admins.Concat(group.Owners).Select(value => AgeRecipient.Create(value).Value)).Value;
        return new RecoveryDeployment(forgejo, database, recipients, project, composeFile, context);
    }

    private static bool ProjectName(string value) => value is { Length: > 0 and <= 128 } && char.IsAsciiLetterOrDigit(value[0])
        && value.All(ch => ch is >= 'a' and <= 'z' or >= '0' and <= '9' or '-' or '_');
}
