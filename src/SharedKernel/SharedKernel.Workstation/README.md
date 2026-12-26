# PandaBear.SharedKernel.Workstation

Convergence steps for the parts of a workstation. Each step reads the host, plans what differs from a declaration, and
changes only that. `dotnet workstation` runs them from `.config/sharedkernel-workstation.json`, and a host can combine them
with its own steps in a `ConvergenceRun`. Targets .NET 11.

| Type | Converges |
| --- | --- |
| `UserUnitsStep` | systemd user units that are enabled and active, and units that are loaded from their current files |
| `AcPowerStep` | the standby and hibernate timeouts of the active Windows power scheme on mains power |
| `HyperVFirewallStep` | Hyper-V firewall rules of a WSL distribution, limited to declared peers and confirmed addresses of the host |
| `UfwStep` | ufw rules, and that ufw is enabled |
| `LibvirtNetworksStep` | libvirt networks that are defined but do not run |

`PodmanPrune` removes unused resources of the local rootless Podman, and `GitHubCliBridge` prepares the GitHub CLI with the
login that another installation keeps in its keyring. Neither is a step, because neither has a state to compare.

```csharp
var configuration = await WorkstationConfiguration.Read(root, cancellationToken);
var run = new ConvergenceRun([new UserUnitsStep(configuration.UserUnits!, new SystemProcessRunner())]);
var report = await run.Run(apply: true, cancellationToken: cancellationToken);
```

## GitHub CLI bridge

`GitHubCliBridge` guards against sending the token to another host by mistake. It is not a boundary against its caller, which
runs as the same account and can start the program of `credentialCli` itself. The
[tool README](../../../tools/SharedKernel.Workstation.Tool/README.md#github-cli-bridge) lists what it refuses and what it does
not prevent.

## Elevation

`UfwStep` and `LibvirtNetworksStep` run every program through the runner that they get, also to read. For an apply, pass a
`SudoProcessRunner` of `SharedKernel.Processes`. A preview of `UfwStep` needs one with `NonInteractive`, because only root can
read ufw; a preview of `LibvirtNetworksStep` can run as the account. Call `Forget` of the runner when either run ends, because
even a preview extends credentials that `sudo` still has.
The changes of `AcPowerStep` and `HyperVFirewallStep` need a process that is already elevated. All of these changes have the
privilege `Elevated`, so a `ConvergenceRun` denies them until its caller authorizes elevation.

## Failures

A state that cannot be read, and an existing rule or network that conflicts with the declaration, make the step blocked before
its first change. A change that the host refuses fails with the reason, and the later changes of the step do not run. Only a
cancellation propagates as an exception.

An invalid declaration fails when the step is created. `WorkstationConfiguration.Read` reports it with the file and the JSON
path instead.

## Platforms

Every type loads on every platform. `WindowsAcPowerStore` and `HyperVFirewallStep` work on Windows, and the others on Linux.
`WindowsAcPowerStore` writes its marker below the registry key that the declaration names, and nothing else there.

The library uses source-generated JSON and platform calls, so it supports trimming and NativeAOT.
