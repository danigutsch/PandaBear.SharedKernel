using System.Text;
using System.Text.Json;
using SharedKernel.Processes;

namespace SharedKernel.Workstation;

/// <summary>
/// Reads and writes Hyper-V firewall rules with the NetSecurity module of Windows. The request goes through an environment variable, so no
/// declared value becomes part of a script, and the module comes from the system directory, so no other module of the account is loaded.
/// </summary>
/// <param name="declaration">The declaration.</param>
/// <param name="runner">Runs Windows PowerShell.</param>
internal sealed class NetSecurityFirewall(HyperVFirewallDeclaration declaration, IProcessRunner runner) : IHyperVFirewall
{
    private const string ModuleVariable = "SHAREDKERNEL_WORKSTATION_NETSECURITY_MODULE";
    private const string RequestVariable = "SHAREDKERNEL_WORKSTATION_HYPERV_REQUEST";

    // WHY: Windows PowerShell adds a Count property to the type of every array. ConvertTo-Json then writes a list of several addresses as an
    // object with value and Count, not as an array.
    private const string Bridge = $$"""
        $ErrorActionPreference = 'Stop'
        [Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
        Import-Module -Name $env:{{ModuleVariable}} -ErrorAction Stop
        $r = ConvertFrom-Json -InputObject $env:{{RequestVariable}}
        if ($r.Operation -eq 'Read') {
            Remove-TypeData -TypeName System.Array -ErrorAction SilentlyContinue
            $items = @(NetSecurity\Get-NetFirewallHyperVRule -All -PolicyStore $r.Store | Where-Object { $_.Name -in $r.Names } |
                Select-Object Name,DisplayName,VMCreatorId,Protocol,LocalPorts,Direction,Action,Enabled,RulePriority,Profiles,LocalAddresses,RemoteAddresses,RemotePorts,PolicyStoreSourceType,EnforcementStatus)
            foreach ($item in $items) {
                foreach ($property in @('Direction','Action','Enabled','Profiles','PolicyStoreSourceType','EnforcementStatus')) {
                    $item.$property = [string]$item.$property
                }
            }
            [Console]::Write((ConvertTo-Json -InputObject $items -Depth 4 -Compress))
        } elseif ($r.Operation -eq 'Create') {
            NetSecurity\New-NetFirewallHyperVRule -Name $r.Name -DisplayName $r.DisplayName -VMCreatorId $r.Creator -Direction $r.Direction -Action $r.Action -Enabled $r.Enabled -Profiles $r.Profiles -RulePriority $r.RulePriority -Protocol $r.Protocol -LocalPorts $r.Port -LocalAddresses $r.LocalAddresses -RemoteAddresses $r.RemoteAddresses | Out-Null
        } elseif ($r.Operation -eq 'Scope') {
            NetSecurity\Set-NetFirewallHyperVRule -Name $r.Name -NewDisplayName $r.DisplayName -LocalAddresses $r.LocalAddresses -RemoteAddresses $r.RemoteAddresses | Out-Null
        } else { throw 'Unknown Hyper-V firewall operation.' }
        """;

    private static readonly string Home = Path.Join(Environment.SystemDirectory, "WindowsPowerShell", "v1.0");

    /// <summary>Gets the path of Windows PowerShell.</summary>
    public string Shell { get; init; } = Path.Join(Home, "powershell.exe");

    /// <summary>Gets the path of the NetSecurity module.</summary>
    public string Module { get; init; } = Path.Join(Home, "Modules", "NetSecurity", "NetSecurity.psd1");

    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">PowerShell failed, or its output is not a list of rules.</exception>
    public async Task<StoredHyperVRule[]> Read(string store, CancellationToken cancellationToken)
    {
        NetSecurityRequest request = new("Read", store, [.. declaration.Rules.Select(static rule => rule.Name)]);
        var output = await Invoke(request, cancellationToken).ConfigureAwait(false);
        try
        {
            using var rows = JsonDocument.Parse(output, new JsonDocumentOptions { AllowDuplicateProperties = false });
            return [.. rows.RootElement.EnumerateArray().Select(StoredHyperVRule.Read)];
        }
        catch (Exception exception) when (exception is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            throw new InvalidOperationException($"The NetSecurity module printed Hyper-V firewall rules of the {store} that are not understood.", exception);
        }
    }

    /// <inheritdoc />
    /// <exception cref="InvalidOperationException">PowerShell failed.</exception>
    public async Task Write(HyperVFirewallRule rule, IReadOnlyList<string> localAddresses, bool create, CancellationToken cancellationToken) => await Invoke(
        new NetSecurityRequest(
            create ? "Create" : "Scope",
            Name: rule.Name,
            DisplayName: rule.DisplayName,
            Creator: declaration.VmCreatorId.ToString("B"),
            Direction: HyperVRuleComparison.Direction,
            Action: HyperVRuleComparison.Action,
            Enabled: HyperVRuleComparison.Enabled,
            Profiles: HyperVRuleComparison.Profiles,
            RulePriority: HyperVRuleComparison.Priority,
            Protocol: rule.Protocol,
            Port: rule.Port,
            LocalAddresses: localAddresses,
            RemoteAddresses: declaration.RemoteAddresses),
        cancellationToken).ConfigureAwait(false);

    private async Task<string> Invoke(NetSecurityRequest request, CancellationToken cancellationToken)
    {
        var startInfo = HostProgram.StartInfo(Shell, "-NoProfile", "-NonInteractive", "-Command", Bridge);
        startInfo.WorkingDirectory = Environment.SystemDirectory;
        startInfo.StandardOutputEncoding = Encoding.UTF8;
        startInfo.Environment["PSModulePath"] = Path.Join(Home, "Modules");
        startInfo.Environment[ModuleVariable] = Module;
        startInfo.Environment[RequestVariable] = JsonSerializer.Serialize(request, NetSecurityJsonContext.Default.NetSecurityRequest);
        return await HostProgram.Output(
            runner, startInfo, $"The {request.Operation} operation of the NetSecurity module", cancellationToken).ConfigureAwait(false);
    }
}
