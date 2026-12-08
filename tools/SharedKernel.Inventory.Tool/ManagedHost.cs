using System.Net;
using SharedKernel.InfrastructureInventory;
using SharedKernel.InfrastructureInventory.Yaml;
using SharedKernel.IO;
using SharedKernel.Processes;
using SharedKernel.Processes.OpenSsh;
using SharedKernel.Results;

namespace SharedKernel.Inventory.Tool;

/// <summary>One selected site host and its independently pinned Linux execution boundary.</summary>
internal sealed class ManagedHost : IDisposable
{
    private ManagedHost(InfrastructureInventory.Inventory site, InventoryHost host, string siteRoot, PinnedSshRunner ssh)
    {
        Site = site;
        Host = host;
        SiteRoot = siteRoot;
        Ssh = ssh;
        Administrative = new AdministrativeRunner(ssh);
    }

    /// <summary>Validated site.</summary>
    internal InfrastructureInventory.Inventory Site { get; }

    /// <summary>Selected host.</summary>
    internal InventoryHost Host { get; }

    /// <summary>Absolute site directory.</summary>
    internal string SiteRoot { get; }

    /// <summary>Pinned login session.</summary>
    internal PinnedSshRunner Ssh { get; }

    /// <summary>Guest commands requiring noninteractive sudo.</summary>
    internal IProcessRunner Administrative { get; }

    /// <summary>Validates the site and resolves public trust and login references before any guest process starts.</summary>
    internal static async Task<Result<ManagedHost>> Open(
        string sitePath, string selector, CancellationToken token, IExecutableResolver? executables = null, IProcessRunner? controller = null)
    {
        var site = await InventoryYamlReader.ReadFile(sitePath, token).ConfigureAwait(false);
        if (site.TryGetError(out var invalid))
        {
            return Result<ManagedHost>.FromError(invalid);
        }

        var host = site.Value.Hosts.FirstOrDefault(host => host.Id == selector);
        if (host?.Management is not { } management)
        {
            return Result.Error<ManagedHost>("Select a declared host with a management endpoint.");
        }

        var access = management.Ssh;
        var identity = Environment.GetEnvironmentVariable(access.IdentityEnvironment);
        if (string.IsNullOrEmpty(identity))
        {
            return Result.Error<ManagedHost>("The selected host's login identity reference is unset.");
        }

        var root = Path.GetDirectoryName(Path.GetFullPath(sitePath))!;
        string pin;
        try
        {
            pin = RepositoryPath.Parse(access.KnownHostsFile).ResolveUnder(root);
        }
        catch (InvalidOperationException)
        {
            return Result.Error<ManagedHost>("The public host pin must resolve inside the site directory.");
        }

        var address = host.Addresses.First(address => address.NetworkId == access.Network);
        var target = new SshTarget(IPAddress.Parse(address.Value), access.Port, access.User, pin, identity);
        var opened = await PinnedSshRunner.Open(target, executables ?? PathExecutableResolver.Default,
            controller ?? new BoundedProcessRunner(TimeSpan.FromMinutes(15)), false, token).ConfigureAwait(false);
        return opened.TryGetError(out var error) ? Result<ManagedHost>.FromError(error) : Result.Ok(new ManagedHost(site.Value, host, root, opened.Value));
    }

    /// <inheritdoc />
    public void Dispose() => Ssh.Dispose();
}
