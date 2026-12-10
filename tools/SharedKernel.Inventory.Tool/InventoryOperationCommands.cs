using System.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Creates the commands that operate on one product or one family of checks, each with its own declaration, apart from the commands that read the site inventory.</summary>
internal static class InventoryOperationCommands
{
    /// <summary>Creates every operation command.</summary>
    internal static Command[] Create()
        => [HostCommandLine.Create(), ServiceCommandLine.Create(), IdentityCommandLine.Create(), PaperlessCommandLine.Create(), MetricCommandLine.Create(), MonitoringCommandLine.Create(), SyncthingCommandLine.Create(), DnsRecordCommandLine.Create(), DnsTransferCommandLine.Create(), ApplianceSessionCommandLine.Create(), HomeAssistantCommandLine.Create(), ForgejoCommandLine.Create(), NtfyCommandLine.Create(), TechnitiumCommandLine.Create(), StorageCommandLine.Create(), WebDavCommandLine.Create(), OpenCloudCommandLine.Create(), AuthentikCommandLine.Create(), EndpointsCommandLine.Create(), PostgresTlsCommandLine.Create(), ProfileCommandLine.Create(), CatalogCommandLine.Create(), ImagesCommandLine.Create(), AccessPolicyCommandLine.Create(), AppConfigCommandLine.Create(), PlacementCommandLine.Create(), FirmwareCommandLine.Create(), RadicaleCommandLine.Create(), SecretsHygieneCommandLine.Create(), JellyfinCommandLine.Create(), ImmichCommandLine.Create(), VaultwardenCommandLine.Create(), RecoveryCommandLine.Create()];
}
