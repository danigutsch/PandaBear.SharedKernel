# PandaBear.SharedKernel.Workstation.Tool

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Converges the parts of a workstation that a repository declares in `.config/sharedkernel-workstation.json`: systemd user
units, the timeouts of Windows on mains power, Hyper-V firewall rules of a WSL distribution, ufw rules, and libvirt
networks. It also prunes the local rootless Podman, and runs the GitHub CLI with the login that another installation keeps
in its keyring. `plan` reports what differs and changes nothing; `apply` changes the host and reads the result back.

## Prerequisites

The programs come from fixed paths, never from `PATH`. Each command needs only its own:

| Command | Needs |
| --- | --- |
| `units` | Linux with `/usr/bin/systemctl` and a running user manager |
| `power` | Windows; `apply` needs an elevated terminal |
| `hyperv-firewall` | Windows with WSL and the NetSecurity module of Windows PowerShell; `apply` needs an elevated terminal |
| `ufw` | Linux with `/usr/sbin/ufw` and `/usr/bin/sudo` |
| `libvirt-network` | Linux with `/usr/bin/sudo`; without libvirt there is nothing to change |
| `podman prune` | Linux with a rootless `/usr/bin/podman` |
| `gh-bridge` | Linux with two installations of the GitHub CLI and a private `XDG_RUNTIME_DIR` |

## Installation

Install a validated candidate as a local tool from a trusted feed. Add the feed to `NuGet.Config`, map
`PandaBear.SharedKernel.*` to it, and map every other package, for example `*`, to the existing source.

```text
dotnet tool install PandaBear.SharedKernel.Workstation.Tool --version <validated-candidate-version>
```

A local tool runs as `dotnet tool run workstation -- units plan`.

## Usage

```text
dotnet workstation units plan
dotnet workstation units apply --root ../machine-config
dotnet workstation power plan
dotnet workstation power apply
dotnet workstation hyperv-firewall plan --distribution Example
dotnet workstation hyperv-firewall apply --distribution Example
dotnet workstation ufw plan --allow-elevation
dotnet workstation ufw apply --allow-elevation
dotnet workstation libvirt-network plan
dotnet workstation libvirt-network apply --allow-elevation
dotnet workstation podman prune
dotnet workstation podman prune --force
dotnet workstation gh-bridge -- pr list
dotnet workstation --help
```

`apply` of `ufw` and `libvirt-network` needs `--allow-elevation`. `ufw plan` needs it too, because ufw prints its rules only to
root. `libvirt-network plan` reads libvirt as the account; add `--allow-elevation` when the access rules of the host hide
networks or guests from the account. A plan runs `sudo -n`, which fails instead of asking for a password, and an apply can ask
for one. Each run that starts `sudo` ends with `sudo -k`, also after a failure or a cancellation, so no later program can elevate
with the cached credentials. This also drops credentials that `sudo` already had in the session.

## GitHub CLI bridge

`gh-bridge` guards against sending the token to another host by mistake. It is not a boundary against its caller, which runs as
the same account and can start the program of `credentialCli` itself.

`gh-bridge` replaces itself with the GitHub CLI, which keeps the terminal and gets every argument after `--` unchanged. To use
it as `gh`, put a script such as this one before the real program on `PATH`, and name it in `shim`:

```sh
#!/bin/sh
exec workstation gh-bridge --root "$HOME/machine-config" -- "$@"
```

It does this:

- It puts the token only into the environment of `cli`, never into a file, an argument, or a message.
- It sets `GH_HOST` to the declared host, and removes `GH_REPO` and every token variable of the caller.
- It sets `GH_CONFIG_DIR` to a new path that does not exist, so aliases, settings, and logins of the account are not read, and
  settings that a command writes are not used again.
- It runs `gh auth` commands in `credentialCli` with its own configuration, and gives them no token.
- It refuses a host, a repository, or an address of another host in the arguments, and a value there that it cannot classify.
  `gh api` accepts a full URL only below `https://<host>/` and `https://api.<host>/`.
- It refuses `--insecure-storage`, `gh alias`, `gh auth setup-git`, and `gh auth status --show-token` without `--hostname`.

Because of the checks, write a command like this:

- Start with the command, then its options. Write options in full, and each short option on its own.
- Put a space before the value of a short option, as in `-R owner/repository`.
- Start the relative path of a file with `./` when it has several directories.
- Use the long option for a value with a colon, such as `--label type:bug`, and put it directly after the command or a complete
  value.

It does not prevent these:

- `gh auth token`, and `gh auth status --show-token` with the declared host, print the token.
- `gh auth git-credential` prints the token of the host that Git names on standard input, which the bridge does not check. Scope
  the helper to the URL of the declared host in the Git configuration, as `credential.https://<host>.helper`.
- `gh auth login`, `logout`, and `switch` change the login that the bridge uses.
- `gh extension install` installs a program, and running an extension gives it the token. Extensions live in the data directory
  of the account, which the bridge does not change.
- Options of `git` or `ssh` after `--` can run another program or connect elsewhere, such as `repo clone ... -- --template`,
  `-c core.sshCommand`, `--upload-pack`, or `codespace ssh -- -o ProxyCommand`.
- `git`, an editor, a pager, or a browser that the GitHub CLI starts gets the same environment.
- A command can infer its repository from the Git remotes of the current directory, which the bridge does not check.
- The text of options such as `--title`, `--body`, and `--header` is not checked.
- A proxy or a certificate that the environment names is used.

## Configuration

`.config/sharedkernel-workstation.json` is strict JSON: `version` must be `1`, and an unknown or repeated property is an
error. Every section is optional, and a command fails when its section is missing.

```json
{
  "version": 1,
  "userUnits": {
    "units": ["example-backup.timer"],
    "reloadUnits": ["example-backup.service"]
  },
  "acPower": {
    "standbySeconds": 0,
    "hibernateSeconds": 0,
    "markerKey": "SOFTWARE\\Example\\PendingPowerActivation"
  },
  "hyperVFirewall": {
    "vmCreatorId": "aaaaaaaa-1111-2222-3333-444444444444",
    "remoteAddresses": ["198.51.100.0/24"],
    "rules": [
      {
        "name": "example-web",
        "displayName": "Example web",
        "acceptedDisplayNames": ["Old example web"],
        "protocol": "TCP",
        "port": "8443"
      }
    ],
    "localAddressCommand": ["C:\\Program Files\\Example\\overlay.exe", "addresses"]
  },
  "ufw": {
    "rules": [{ "port": "8443/tcp", "action": "allow", "aliases": ["ExampleWeb"] }]
  },
  "libvirtNetworks": {
    "connection": "qemu:///system",
    "stopped": ["example-net"]
  },
  "podmanPrune": {
    "olderThanHours": 168,
    "resources": ["container", "image", "network"]
  },
  "gitHubCliBridge": {
    "host": "github.com",
    "credentialCli": "/opt/example/gh",
    "cli": "/usr/bin/gh",
    "shim": "~/.local/bin/gh"
  }
}
```

| Property | Meaning |
| --- | --- |
| `userUnits.units` | Units that are enabled and active. |
| `userUnits.reloadUnits` | Units that are only loaded from their current files, such as the service of a timer. Optional. |
| `acPower.standbySeconds`, `hibernateSeconds` | Idle seconds on mains power in the active power scheme; `0` means never. |
| `acPower.markerKey` | A key below `HKEY_LOCAL_MACHINE` that only this command uses. It records settings that an interrupted apply wrote but did not activate. |
| `hyperVFirewall.vmCreatorId` | The creator of the virtual machines, as `Get-NetFirewallHyperVVMCreator` prints it. |
| `hyperVFirewall.remoteAddresses` | The ranges of the peers, in CIDR notation. |
| `hyperVFirewall.rules` | `protocol` is `TCP` or `UDP`, and `port` a port or a range such as `8000-8010`. An existing rule with one of the `acceptedDisplayNames` and without an address scope is taken over. |
| `hyperVFirewall.localAddressCommand` | An absolute program and its arguments. It prints the addresses of the host in the declared ranges, one in each line. |
| `ufw.rules` | `port` is a port or a range with its protocol, such as `8000:8010/udp`; `action` is `allow`, `limit`, `deny`, or `reject`. `aliases` are the service names and application profiles that mean the same port. |
| `libvirtNetworks` | `connection` is a local system connection, and `stopped` names the networks that do not run and do not start by themselves. |
| `podmanPrune` | The least age, and the kinds in order: `container`, `image`, `network`, `volume`. |
| `gitHubCliBridge` | `host` is the only host that is served. `credentialCli` holds the login and runs every `gh auth` command, and `cli` runs all others. `shim` is the script that starts the bridge, which neither program may be. Paths are absolute or start with `~/`. |

## Behavior

- `units` reloads the user manager before it starts a unit, and never stops or disables one.
- `power` never selects another power scheme, and stops when another one becomes active.
- `hyperv-firewall` accepts an address only when it is in a declared range and an active network interface has it, and checks
  this again before each write. An existing rule with other settings stops it before the first change.
- `ufw` adds the missing rules first and enables ufw only when all of them were added. It keeps every other rule. An earlier rule
  that decides the same traffic in another way stops it before the first change.
- `libvirt-network` changes a network only while libvirt has no guest, running or not, and only when the network has a stored
  definition, which it keeps.
- `podman prune` refuses an engine that is remote or not rootless, and ignores `CONTAINER_HOST` and `CONTAINER_CONNECTION`.

## Exit codes

| Code | Meaning |
| --- | --- |
| 0 | The host matches the declaration, or the command did its work. |
| 1 | `plan` found a difference, a change failed, or the host still differs after `apply`. |
| 2 | The request was refused or the state cannot be known: a missing section, another operating system, missing elevation, a conflict, or credentials of `sudo` that may still be cached. |

A command line that does not parse exits with 1. `gh-bridge` exits with the code of the program that it becomes.

## Package identity

The package is `PandaBear.SharedKernel.Workstation.Tool`, the assembly is `SharedKernel.Workstation.Tool`, and the command
is `workstation`. The engine is `PandaBear.SharedKernel.Workstation`.
