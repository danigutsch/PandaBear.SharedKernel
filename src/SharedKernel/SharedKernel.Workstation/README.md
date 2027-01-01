# PandaBear.SharedKernel.Workstation

Convergence steps for the parts of a workstation. Each step reads the host, plans what differs from a declaration, and
changes only that. `dotnet workstation` runs them from `.config/sharedkernel-workstation.json`, and a host can combine them
with its own steps in a `ConvergenceRun`. Targets .NET 11.

| Type | Converges |
| --- | --- |
| `UserUnitsStep` | systemd user units that are enabled and active, and units that are loaded from their current files |
| `AcPowerStep` | the standby and hibernate timeouts of the active Windows power scheme on mains power |
| `HyperVFirewallStep` | Hyper-V firewall rules of a WSL distribution, limited to declared peers and, with an address command, to confirmed addresses of the host |
| `LoopbackOrderStep` | a prefix policy that makes Windows prefer 127.0.0.1 to ::1 for `localhost` |
| `WorkstationSteps.DynamicPorts` | the TCP ports that Windows gives to outgoing connections |
| `WorkstationSteps.WslBoot` | the scheduled task that starts a WSL distribution with Windows, before anyone signs in |
| `WorkstationSteps.Fonts` | the fonts below the home directory that Windows offers to the programs of the account |
| `WorkstationSteps.TailscaleSignIn` | the sign-in of a Windows or Linux host to its tailnet, which a person completes in a browser |
| `WorkstationSteps.Tailscale` | the mode of Tailscale on Windows that keeps it connected while nobody is signed in |
| `UfwStep` | ufw rules, and that ufw is enabled |
| `LanRouteStep` | a routing rule that keeps the local network on the link while an overlay network has a route for the same prefix |
| `LibvirtNetworksStep` | libvirt networks that are defined but do not run |
| `HomeFilesStep` | files and symbolic links of the home directory: copies, templates, merged JSON objects, settings of coding agents, single lines, Git configurations, a script that the PowerShell profile runs, and the settings of Windows Terminal |
| `PrivateFilesStep` | files that only their owner can read, with values of a decrypted document |
| `GitCredentialsStep` | credentials that the credential helper of Git keeps, with values of a decrypted document |
| `SshClientStep` | hosts with pinned keys that the SSH client of the account knows |
| `AuthorizedKeysStep` | public keys that may log in to the account, beside the entries that it does not manage |
| `SshListenerStep` | the OpenSSH server of Debian or Ubuntu, which listens only while the account has an authorized key |
| `EngineServerStep` | the private API socket of a rootless Podman, and units that must be off, such as one that offers it on the network |
| `WorkstationSteps.EnginePipe` | the Windows named pipe of the engine of a WSL distribution, for programs that speak the Docker API |
| `EngineClientStep` | one named Podman connection that reaches such an engine through SSH |
| `WorkstationSteps.EngineLocal` | nothing: it checks the socket of an engine that another account of the host offers, and the Compose plugin of the Docker CLI |
| `WslConfStep` | keys of `/etc/wsl.conf` |
| `WslJournalStep` | limits of systemd-journald in a WSL distribution |
| `SystemFilesStep` | files below `/etc` that root installs from the repository |
| `DconfStep` | dconf keys of the account |
| `AccountStep` | the login shell of the account, and groups that it is a member of |
| `SystemdDropInsStep` | drop-in files with limits, times, and tmpfs options for units of the system manager |
| `MarkerFilesStep` | empty files whose presence is a setting |
| `CpuPackagesStep` | the microcode package for the processor of a physical host |
| `GuestVmSteps` | a virtual machine whose network leaves the host only through an allowlist proxy, with its storage, bridge, firewall rules, and host key |

`WslHealthCheck` compares the processors, the memory, and the journal limits of a WSL distribution with the declaration, and
`HttpNotifier` sends its problems to an HTTPS address. Neither changes the host.

`PodmanPrune` removes unused resources of the local rootless Podman, and `GitHubCliBridge` prepares the GitHub CLI with the
login that another installation keeps in its keyring. Neither is a step, because neither has a state to compare.

```csharp
var configuration = await WorkstationConfiguration.ReadTrusted(FilePaths.ResolveLinks(root), cancellationToken);
var run = new ConvergenceRun([new UserUnitsStep(configuration.UserUnits!, new SystemProcessRunner())]);
var report = await run.Run(apply: true, cancellationToken: cancellationToken);
```

## Every section

`WorkstationConverge` reads the configuration with `ReadTrusted`, runs the step of every declared section in one fixed order, reads all of
them again after an apply, and makes `sudo` forget its credentials at the end. `WorkstationSteps` creates the single steps in the same way
from a configuration that the caller must read with `ReadTrusted`, and `WorkstationHost.Current()` describes the present host to both. The
[tool README](../../../tools/SharedKernel.Workstation.Tool/README.md#converge) has the order and what does not take part.

```csharp
var root = FilePaths.ResolveLinks(repositoryRoot);
var converge = new WorkstationConverge(root, WorkstationHost.Current()) { AllowElevation = true };
var report = await converge.Run(apply: true, cancellationToken);
var isClean = report.Run.IsComplete && report.Verification!.IsComplete && report.CredentialFailure is null;
```

Four sections need a private document. This library reads neither encrypted files nor a vault: `ReadDocuments` is a function of the caller that gets the `documents`
section and whether the run is an apply. It runs once, before the first observation, and returns a `ConvergeDocuments` with a
`ConvergeDocument` for each asked section: a revision, such as the SHA-256 of the encrypted file, and for an apply the JSON text. The
run reads all of them before the first step and refuses keys for another `Device`. It overwrites its copies before the first step, except the
ones of `privateFiles` and `gitCredentials`, which it overwrites when it ends. An apply first makes `sudo` forget its credentials, and an elevated process never calls
the function and blocks the four sections. A plan
compares a document that has its text, such as one from a vault, and `NotCompared` names the steps whose difference it cannot know. `DocumentDeclaration.Member` can lead through nested members: the
caller splits it at each `.`, which is never a part of a name. Without `ReadDocuments` these sections do not run and are in `Notes`.

`PackageSteps` takes steps of the caller that install programs, such as `ExternalAssetsStep` and `PackagesStep` of
`PandaBear.SharedKernel.Packages`. They run before the sections of root, which need the last of them. An apply runs `sudo -k` around each of
them.

Print `Notes` and `CredentialFailure` too. The messages name the options of the tool, such as `--allow-elevation` for `AllowElevation`.

## Guest VM

`GuestVmSteps.Create` returns the steps of the `guestVm` section, which share one run and need the order that they have. `WorkstationConverge` does not run
them and says so in `Notes`. `GuestTokenDelivery` delivers a short-lived token into the guest: the caller creates the token, for
example with `SharedKernel.GitHubApp`, after `Check` passed, and this library sends no request to a service. The caller also names the program that relays through
`GuestConnection`, whose socket the kernel keeps on one network device. That needs Linux 5.7 or later for an account without rights, and the delivery needs OpenSSH 8.5 or later.
The token goes to the guest on standard input, so the host keeps no file with it.

```csharp
var guest = GuestVmSteps.Create(steps);
var report = await new ConvergenceRun(guest.Steps).Run(apply: true, (_, _) => true, cancellationToken);

var delivery = GuestTokenDelivery.Create(configuration, WorkstationHost.Current(), [Environment.ProcessPath!, "guest-vm", "connect"]);
await delivery.Check(cancellationToken);
await delivery.Deliver(token, cancellationToken);
```

The [tool README](../../../tools/SharedKernel.Workstation.Tool/README.md#guest-vm) describes the section, what each step protects, and how to remove a guest.

## Another machine

`RemoteSteps.Create` reads the committed files of a profile with a `remote` section and returns the steps that send them to the machine through SSH, install
its SDK and pinned tools, and compare its settings. Print `Notes` with escaped control characters, because the machine wrote them.

```csharp
var remote = await RemoteSteps.Create(configuration, root, WorkstationHost.Current(), cancellationToken);
var report = await new ConvergenceRun(remote.Steps).Run(apply: true, cancellationToken: cancellationToken);
```

The [tool README](../../../tools/SharedKernel.Workstation.Tool/README.md#another-machine) describes the section and what the machine needs.

## Home directory

`HomeFilesStep` takes the directory of the sources and the home directory, and never leaves either. A host adds a kind of file by
passing an `IHomeFileKind` with its name. The kind only returns the content; the step reads the files, writes with owner-only
permissions, and keeps a target that changed meanwhile.

```csharp
var kinds = new Dictionary<string, IHomeFileKind> { ["example-settings"] = new ExampleSettingsKind() };
var step = new HomeFilesStep(configuration.HomeFiles!, assets, home, kinds, runtimeDirectory, configuration.PrivateFiles);
```

The step reads no environment for its variables: the caller passes the runtime directory, or `null`. On Linux and macOS a directory that
is not private to the account blocks the step. With `privateFiles`, the settings of an agent take a host only
from a private file that the receipt lists unchanged. Without it, they take it from any file that only the account can read. While no such file decides the host, the step is blocked when an installed list would lose an entry. It is also blocked when a link or an alias would lead to nothing, unless
the `HomeLink` has `mayBeMissing`.

`SshHost.ParseDocument` and `InboundKeys.ParseDocument` read the protected documents of `SshClientStep` and `AuthorizedKeysStep`. Their
messages name a line or a property, and never a value. A parsed document stays in managed memory, which cannot be cleared.
`InboundKeys.HasSameKeys` compares the declared keys with those in a member of another JSON object, as sets of type and key without the
comments. It refuses an entry with login options instead of ignoring them.

These steps and `SshListenerStep` follow no link below the home directory. On Linux they also hold the directories open and take one
lock on the home directory for each change. Another program that does not take the lock can still change a target of
`HomeFilesStep` or `SshClientStep` between the last comparison and the replacement. `AuthorizedKeysStep` closes that gap with an exchange that it
can undo. The [tool README](../../../tools/SharedKernel.Workstation.Tool/README.md#home-files) describes the kinds and the
recovery directory.

`HomeFilesStep.Notes` has what the last observation found that needs no change of the step, such as a credential helper that Git
never asks, or an entry that was left out. A host should print it. The kinds for Git start `git` with a cleared environment, and `powershell-profile` starts `pwsh`
without a profile. Neither runs a repository hook or a script of the user.

## Private files

`PrivateFilesStep` puts values of a decrypted JSON document into private files. The caller decrypts the document, for example with
`SharedKernel.Secrets`, and passes the bytes. The library neither names a document nor starts a program that decrypts it.

```csharp
using var document = PrivateDocument.Parse(plaintext);
CryptographicOperations.ZeroMemory(plaintext);
var step = new PrivateFilesStep(configuration.PrivateFiles!, document, home, revision);
```

The declaration decides where the secrets go, so read it with `WorkstationConfiguration.ReadTrusted`.

`PrivateFilesStep.IsDelivered` compares the receipt of the last delivery without the document, so a caller can skip the decryption. The
[tool README](../../../tools/SharedKernel.Workstation.Tool/README.md#private-files) has the formats and what the receipt holds.
`GitCredentialsStep.IsDelivered` does the same for credentials, and also asks Git whether it still has each one.
Disposal overwrites the bytes of the document, which the garbage collector never copies. The runtime can still keep copies of single values in
memory until the process ends.

## GitHub CLI bridge

`GitHubCliBridge` guards against sending the token to another host by mistake. It is not a boundary against its caller, which
runs as the same account and can start the program of `credentialCli` itself. The
[tool README](../../../tools/SharedKernel.Workstation.Tool/README.md#github-cli-bridge) lists what it refuses and what it does
not prevent.

## Container engine

`EngineServerStep` enables `podman.socket`, which Podman ships, and stops and disables the units that the declaration forbids. `EngineClientStep` runs
`podman system connection` with the absolute path that it gets. It refuses to run elevated, without a pinned key of the SSH server in
`.ssh/known_hosts`, or when the SSH configuration can give that server another name. Neither opens a connection, reads a private key, or
pins the key of the server itself.

The step of `WorkstationSteps.EnginePipe` does these things on Windows for an engine in a WSL distribution of the same host. It creates a key without a
passphrase, reads the key of the SSH server from the file system of the distribution, authorizes its own key for forwarding only, and runs
`win-sshproxy.exe` of Podman now and at sign-in. It never replaces a key, a pin, an unknown value of a variable, or the pipe of another program.

The [tool README](../../../tools/SharedKernel.Workstation.Tool/README.md#container-engine) has the
prerequisites, how to pin that key for Podman, and the limits.

## Notifications

`NotificationRecipient.ParseDocument` reads the address and the secret for a `HttpNotifier` from a protected document, and its messages
quote nothing of it. Both stay in managed memory, which cannot be cleared. A handler that you pass decides about
redirects, cookies, and revocation itself; the default one follows no redirect.

## Elevation

`UfwStep` and `LibvirtNetworksStep` run every program through the runner that they get, also to read. For an apply, pass a
`SudoProcessRunner` of `SharedKernel.Processes`. A preview of `UfwStep` needs one with `NonInteractive`, because only root can
read ufw; a preview of `LibvirtNetworksStep` can run as the account. Call `Forget` of the runner when either run ends, because
even a preview extends credentials that `sudo` still has.
`LanRouteStep` starts no program before it has checked the prefix in its private file, which is the only value from such a file that root gets. Print its `Notes`, which
say why a host cannot have the rule although nothing is wrong. The [tool README](../../../tools/SharedKernel.Workstation.Tool/README.md#the-local-network-beside-an-overlay-network) has every state.
The other steps that change the system read as the account through their own runner, and use the elevated one only for changes.
`SshListenerStep`, `WslConfStep`, `WslJournalStep`, `SystemFilesStep`, `SystemdDropInsStep`, and `MarkerFilesStep` are each one change
that is undone as a whole when a part fails, and they need the private runtime directory of the account to stage files. `AccountStep` and
`CpuPackagesStep` run one program for each change and undo nothing, and `LanRouteStep` undoes nothing either. Give the `SudoProcessRunner` of `CpuPackagesStep` the variable
`DEBIAN_FRONTEND` with the value `noninteractive`, because a package could otherwise ask a question that nobody answers. `WorkstationConverge`
uses one `SudoProcessRunner` with that variable for all steps.

Root acts on the declarations of all these steps. A host that builds the steps itself and reads the declarations from the file must use
`ReadTrusted`, which refuses a configuration that another account could change. `WorkstationConfiguration.Read` does not check that, and
the steps cannot tell where a declaration comes from:

```csharp
var configuration = await WorkstationConfiguration.ReadTrusted(FilePaths.ResolveLinks(root), cancellationToken);
```

Use it for the other steps too, because the configuration also decides which programs run, such as the one of `localAddressCommand` in
`HyperVFirewallStep`, those of `GitHubCliBridge`, and what a dconf key starts, and where a secret goes, as for `HttpNotifier`. It works on
Linux, macOS, and Windows. On macOS it checks the directories by path, so an exchange between the check and the opening of the file is not
excluded. `FilePaths` is in `SharedKernel.IO`.

The changes of `AcPowerStep`, `HyperVFirewallStep`, `LoopbackOrderStep`, and the step of `WorkstationSteps.DynamicPorts` need a process that is already elevated. All of these changes have the
privilege `Elevated`, so a `ConvergenceRun` denies them until its caller authorizes elevation.

`DconfStep` changes only what belongs to the account and must not run as root. Its plan shows the values, so do not declare a secret there. The [tool README](../../../tools/SharedKernel.Workstation.Tool/README.md#desktop-and-account)
has what each declaration accepts, and why.

## Failures

A state that cannot be read, and an existing rule or network that conflicts with the declaration, make the step blocked before
its first change. A change that the host refuses fails with the reason, and the later changes of the step do not run. Only a
cancellation propagates as an exception.

An invalid declaration fails when the step is created. `WorkstationConfiguration.Read` reports it with the file and the JSON
path instead.

## Platforms

Every type loads on every platform. `WindowsAcPowerStore`, `HyperVFirewallStep`, and `LoopbackOrderStep` work on Windows, `HomeFilesStep` everywhere except for its kind `git-home`, `EngineClientStep` and `PrivateFilesStep` everywhere, the steps of `WorkstationSteps.EnginePipe`, `DynamicPorts`, `Tailscale`, `Fonts`, and `WslBoot` on Windows, `SshClientStep` and the step of `WorkstationSteps.EngineLocal` on Linux and macOS, and the others on Linux.
`WindowsAcPowerStore` writes its marker below the registry key that the declaration names, and nothing else there.

The library uses source-generated JSON and platform calls, so it supports trimming and NativeAOT.

## Git credential helper

`GitCredentialExchange` reads the description of a credential that Git writes to a helper and writes the answer. `GitCredentialRequest`
keeps the password as bytes and overwrites them when it is disposed. `SecretToolKeyring` finds, stores and clears credentials in the
Secret Service keyring of the desktop session through `secret-tool`, and touches only the items that it stored itself.
