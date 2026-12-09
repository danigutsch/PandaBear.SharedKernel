using SharedKernel.IO;
using SharedKernel.Results;

namespace SharedKernel.InfrastructureInventory;

/// <summary>Checks the connection, credential references and path boundaries used for explicit provisioning.</summary>
internal static class ManagementValidation
{
    /// <summary>Validates an optional host management declaration.</summary>
    internal static void Validate(InventoryHost host, string location, IReadOnlyList<InventoryService> services, ValidationErrors errors)
    {
        if (host.Management is not { } management)
        {
            return;
        }

        var ssh = management.Ssh;
        var field = location + ".management";
        if (host.Addresses.Count(address => address.NetworkId == ssh.Network) != 1 || ssh.Port is < 1 or > 65535)
        {
            errors.Add(field, "Management requires exactly one host address on the selected network and a valid port.");
        }

        if (string.IsNullOrWhiteSpace(ssh.User) || ssh.User[0] == '-' || !ssh.User.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.'))
        {
            errors.Add(field + ".user", "Supply a Linux login account name.");
        }

        if (!RepositoryPath.IsValid(ssh.KnownHostsFile) || ssh.KnownHostsFile.Any(char.IsControl))
        {
            errors.Add(field + ".knownHostsFile", "Supply a site-relative path to the dedicated host pin.");
        }

        if (string.IsNullOrEmpty(ssh.IdentityEnvironment) || !char.IsAsciiLetterUpper(ssh.IdentityEnvironment[0])
            || !ssh.IdentityEnvironment.All(c => char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c) || c == '_'))
        {
            errors.Add(field + ".identityEnvironment", "Supply an uppercase environment variable naming the login identity file.");
        }

        if (string.IsNullOrEmpty(management.Project) || management.Project.Length > 63 || !char.IsAsciiLetterOrDigit(management.Project[0])
            || !management.Project.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '-' or '_'))
        {
            errors.Add(field + ".project", "Supply a lowercase Compose project name of up to 63 characters.");
        }

        ValidateRoots(management, services.Where(service => service.Host == host.Id), field, errors);
    }

    private static void ValidateRoots(HostManagement management, IEnumerable<InventoryService> services, string field, ValidationErrors errors)
    {
        var stage = management.StagingRoot;
        var state = management.StateRoot;
        if (!GuestPath(stage) || !GuestPath(state))
        {
            errors.Add(field, "Guest working directories require absolute paths with literal directory names.");
        }
        else if (Overlaps(stage, state) || services.Any(service => Conflicts(service.StorageRoot) || service is PaperlessService archive && Conflicts(archive.Library.Root)))
        {
            errors.Add(field, "Staging, deployment state and service data require disjoint directories.");
        }

        bool Conflicts(string root) => Overlaps(root, stage) || Overlaps(root, state);
    }

    private static bool GuestPath(string path) => path.StartsWith('/', StringComparison.Ordinal)
        && path.Split('/').Skip(1).All(part => part is not ("" or "." or "..") && part.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.'));

    private static bool Overlaps(string left, string right) => left == right || left.StartsWith(right + "/", StringComparison.Ordinal)
        || right.StartsWith(left + "/", StringComparison.Ordinal);
}
