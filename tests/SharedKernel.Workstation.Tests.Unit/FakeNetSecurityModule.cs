namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>A PowerShell module in place of NetSecurity, whose read returns two rules and whose write stores its parameters in a file.</summary>
internal sealed class FakeNetSecurityModule : IDisposable
{
    private const string Module = """
        function Get-NetFirewallHyperVRule { param([switch]$All, $PolicyStore)
            foreach ($name in 'example-web','unrelated') {
                [pscustomobject]@{ Name=$name; DisplayName="$PolicyStore"; VMCreatorId='{aaaaaaaa-1111-2222-3333-444444444444}'; Protocol='TCP'; LocalPorts=@('8443');
                    Direction=[DayOfWeek]1; Action='Allow'; Enabled='True'; RulePriority=2; Profiles='Any'; LocalAddresses='198.51.100.7'; RemoteAddresses=(Write-Output -NoEnumerate ([string[]]@('198.51.100.0/24','2001:db8:1::/48'))); RemotePorts=$null;
                    PolicyStoreSourceType='Local'; EnforcementStatus='OK' } } }
        function New-NetFirewallHyperVRule { param($Name,$DisplayName,$VMCreatorId,$Direction,$Action,$Enabled,$Profiles,$RulePriority,$Protocol,$LocalPorts,$LocalAddresses,$RemoteAddresses)
            Set-Content -LiteralPath (Join-Path $PSScriptRoot 'written') -NoNewline -Value "$Name|$DisplayName|$VMCreatorId|$RulePriority|$LocalPorts|$($LocalAddresses -join ',')|$($RemoteAddresses -join ',')" }
        function Set-NetFirewallHyperVRule { param($Name,$NewDisplayName,$LocalAddresses,$RemoteAddresses)
            Set-Content -LiteralPath (Join-Path $PSScriptRoot 'written') -NoNewline -Value "$Name|$NewDisplayName|$($LocalAddresses -join ',')|$($RemoteAddresses -join ',')" }
        Export-ModuleMember -Function *
        """;

    private readonly TemporaryDirectory _directory = new();

    /// <summary>Creates the module.</summary>
    public FakeNetSecurityModule()
    {
        var path = Path.Combine(_directory.Path, "NetSecurity.psm1");
        File.WriteAllText(path, Module);
        NetSecurityFirewall windows = new(HyperVScenario.Declaration, new BoundedProcessRunner()) { Module = path };

        // WHY: Windows PowerShell writes some lists in another way than PowerShell 7, so on Windows the tests need the real shell of the step.
        Firewall = OperatingSystem.IsWindows()
            ? windows
            : new NetSecurityFirewall(HyperVScenario.Declaration, new BoundedProcessRunner()) { Module = path, Shell = PathExecutableResolver.Default.Resolve("pwsh") };
    }

    /// <summary>Gets the firewall that uses the module through a real PowerShell.</summary>
    public NetSecurityFirewall Firewall { get; }

    /// <summary>Gets the parameters of the last write.</summary>
    public string Written => File.ReadAllText(Path.Combine(_directory.Path, "written"));

    /// <inheritdoc />
    public void Dispose() => _directory.Dispose();
}
