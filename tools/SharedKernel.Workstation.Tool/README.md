# PandaBear.SharedKernel.Workstation.Tool

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Converges the parts of a workstation that a repository declares in `.config/sharedkernel-workstation.json`: systemd user
units, the timeouts of Windows on mains power, Hyper-V firewall rules of a WSL distribution, ufw rules, a routing rule for the local network, libvirt networks,
files and links of the home directory, private files with values of a decrypted document, credentials that Git keeps with such values, the hosts of the SSH client, the keys and the listener of the SSH server, a container
engine that other hosts reach through SSH, the settings of a WSL distribution, files below `/etc`, dconf keys, the login shell and the
groups of your account, systemd drop-in files, the package for the processor, and a virtual machine whose network leaves the host only through an allowlist proxy. It also reports the health of a WSL distribution,
sets up another machine through SSH, prunes the local rootless Podman, runs the GitHub CLI with the login that another installation keeps in its keyring, and answers Git as a credential helper
that keeps credentials in the keyring of a Linux desktop session. `plan`
reports what differs and changes nothing; `apply` changes the host and reads the result back.

## Prerequisites

The programs come from fixed paths, and only `sops`, `podman` of `engine client`, `win-sshproxy.exe` of `engine pipe` beside `podman`, `pwsh`, `ssh` and `git` of `remote`, and on Windows `git` from `PATH`, where on every platform only absolute directories count. The settings name the paths of four others: the program of
`hyperVFirewall.localAddressCommand`, `credentialCli` and `cli` of `gitHubCliBridge`, and `docker` of `engine.local`. Each command needs only its own:

| Command | Needs |
| --- | --- |
| `converge` | What the command of each declared section needs, `sops` on `PATH` for an `apply` with encrypted files in `documents`, the program of the [vault](#vault-items) for vault items, and what the [packages tool](../SharedKernel.Packages.Tool/README.md) needs for declared packages |
| `units` | Linux with `/usr/bin/systemctl` and a running user manager |
| `power` | Windows; `apply` needs an elevated terminal |
| `hyperv-firewall` | Windows with WSL and the NetSecurity module of Windows PowerShell; `apply` needs an elevated terminal |
| `loopback-order` | Windows; `apply` needs an elevated terminal |
| `dynamic-ports` | Windows; `apply` needs an elevated terminal |
| `tailscale` | Windows with Tailscale 1.102.1 or later |
| `tailscale sign-in` | Windows or Linux with Tailscale, and a person with a browser; `apply` needs `/usr/bin/sudo` on Linux, and no elevated terminal on Windows |
| `fonts` | Windows |
| `wsl-boot` | Windows with WSL; `apply` needs an elevated terminal |
| `ufw` | Linux with `/usr/sbin/ufw` and `/usr/bin/sudo` |
| `lan-route` | Linux with `/usr/sbin/ip`, and with `/usr/bin/nmcli`, a running NetworkManager, and `/usr/bin/sudo` for a change |
| `libvirt-network` | Linux with `/usr/bin/sudo`; without libvirt there is nothing to change |
| `home-files` | Nothing; links and the kind `git-home` need Linux or macOS, the kinds for Git need Git (`/run/current-system/sw/bin/git` on NixOS, `/usr/bin/git` on other Linux and macOS systems, `git` on `PATH` on Windows), version 2.32 or later when `git.credentials` has an entry, and `powershell-profile` needs `pwsh` 7.4 or later on `PATH` |
| `private-files` | Nothing |
| `git-credentials` | Linux with Git (`/run/current-system/sw/bin/git` on NixOS, `/usr/bin/git` otherwise) and a credential helper of your account for each declared address |
| `git-keyring` | Linux with `/usr/bin/secret-tool`, which the package `libsecret-tools` of Debian and Ubuntu installs, and the Secret Service keyring of a desktop session, such as GNOME Keyring, on the session bus that `DBUS_SESSION_BUS_ADDRESS` names |
| `git-token-file` | Nothing |
| `ssh-client` | Linux or macOS |
| `authorized-keys` | Linux with glibc; `match` needs `sops` on `PATH` |
| `ssh-listener` | Linux with systemd, `/usr/bin/sudo`, the OpenSSH server of Debian or Ubuntu, and a private `XDG_RUNTIME_DIR` |
| `engine server` | Linux, also inside WSL, with a running user manager and a rootless Podman with its unit `podman.socket` |
| `engine client` | Linux, macOS, or Windows with `podman` on `PATH`, and the key of the SSH server in `~/.ssh/known_hosts`; not in an elevated terminal |
| `engine pipe` | Windows with the OpenSSH client of Windows and Podman, whose installer puts `win-sshproxy.exe` beside the `podman` of `PATH`, and a WSL distribution with OpenSSH, its ECDSA host key, `flock`, and the engine of `engine server`; not in an elevated terminal |
| `engine local` | Linux or macOS with the Docker CLI and `/usr/bin/stat`; not as root |
| `wsl conf` | A WSL distribution with `/usr/bin/sudo` and a private `XDG_RUNTIME_DIR` |
| `wsl journal` | The same, with systemd |
| `wsl health` | A WSL distribution; `/usr/bin/systemd-analyze` only for limits of the journal |
| `system-files` | Linux with `/usr/bin/sudo` and a private `XDG_RUNTIME_DIR`; `/usr/bin/dconf` only for `updateDconf` |
| `dconf` | Linux with `/usr/bin/dconf` and the session of the account |
| `account` | Linux with `/usr/bin/sudo`, `/usr/bin/getent`, `/usr/bin/id`, and `/usr/sbin/usermod` |
| `systemd-dropins` | Linux with systemd, `/usr/bin/sudo`, and a private `XDG_RUNTIME_DIR` |
| `marker-files` | Linux with `/usr/bin/sudo` and a private `XDG_RUNTIME_DIR` |
| `cpu-packages` | Debian or Ubuntu with systemd and `/usr/bin/sudo` |
| `guest-vm plan`, `guest-vm apply` | Linux with systemd, ZFS, `/usr/bin/sudo`, and a private `XDG_RUNTIME_DIR`, and the programs that [Guest VM](#guest-vm) lists |
| `guest-vm token` | Linux 5.7 or later with `/usr/bin/ssh` from OpenSSH 8.5 or later, a GitHub App, and a guest that `guest-vm apply` created |
| `guest-vm connect` | Linux 5.7 or later, the first version that lets an account without rights bind a connection to a network device |
| `remote` | Linux or macOS with `ssh` of OpenSSH 8.7 or later and `git` on `PATH`; the machine needs what [Another machine](#another-machine) lists |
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
dotnet workstation converge plan
dotnet workstation converge apply --allow-elevation
dotnet workstation converge plan --distribution Example
dotnet workstation converge plan --assets ../machine-config/files
dotnet workstation converge plan --device example-desk --secrets-root ../secrets
dotnet workstation converge apply --device example-desk --identity /home/example/age-identity.txt
dotnet workstation units plan
dotnet workstation units apply --root ../machine-config
dotnet workstation power plan
dotnet workstation power apply
dotnet workstation hyperv-firewall plan --distribution Example
dotnet workstation hyperv-firewall apply --distribution Example
dotnet workstation loopback-order plan
dotnet workstation loopback-order apply
dotnet workstation dynamic-ports plan
dotnet workstation dynamic-ports apply
dotnet workstation tailscale plan
dotnet workstation tailscale apply
dotnet workstation tailscale sign-in plan
dotnet workstation tailscale sign-in apply --allow-elevation
dotnet workstation fonts plan
dotnet workstation fonts apply
dotnet workstation wsl-boot plan --distribution Example
dotnet workstation wsl-boot apply --distribution Example
dotnet workstation ufw plan --allow-elevation
dotnet workstation ufw apply --allow-elevation
dotnet workstation lan-route plan
dotnet workstation lan-route apply --allow-elevation
dotnet workstation libvirt-network plan
dotnet workstation libvirt-network apply --allow-elevation
dotnet workstation home-files plan
dotnet workstation home-files apply --assets ../machine-config/files
dotnet workstation private-files status --revision 0123abcd
dotnet workstation private-files plan --revision 0123abcd
dotnet workstation private-files apply --revision 0123abcd
dotnet workstation git-credentials status --revision 0123abcd
dotnet workstation git-credentials plan --revision 0123abcd
dotnet workstation git-credentials apply --revision 0123abcd
dotnet workstation git-keyring get
dotnet workstation git-token-file --address https://forge.example.com --username example-agent --file /home/example/.config/example/forge-token get
dotnet workstation ssh-client plan
dotnet workstation ssh-client apply
dotnet workstation authorized-keys plan --device example-desk
dotnet workstation authorized-keys apply --device example-desk
dotnet workstation authorized-keys match --device example-desk --member sshKeys --identity /home/example/.config/age/work.txt
dotnet workstation authorized-keys match --device example-desk --member sshKeys --identity /home/example/.config/age/work.txt --secrets-root ../secrets
dotnet workstation ssh-listener plan
dotnet workstation ssh-listener apply --allow-elevation
dotnet workstation engine server plan
dotnet workstation engine server apply
dotnet workstation engine client plan
dotnet workstation engine client apply
dotnet workstation engine pipe plan
dotnet workstation engine pipe apply
dotnet workstation engine local plan
dotnet workstation wsl conf plan
dotnet workstation wsl conf apply --allow-elevation
dotnet workstation wsl journal plan
dotnet workstation wsl journal apply --allow-elevation
dotnet workstation wsl health
dotnet workstation wsl health --notify
dotnet workstation system-files plan
dotnet workstation system-files apply --allow-elevation
dotnet workstation dconf plan
dotnet workstation dconf apply
dotnet workstation account plan
dotnet workstation account apply --allow-elevation
dotnet workstation systemd-dropins plan
dotnet workstation systemd-dropins apply --allow-elevation
dotnet workstation marker-files plan
dotnet workstation marker-files apply --allow-elevation
dotnet workstation cpu-packages plan
dotnet workstation cpu-packages apply --allow-elevation
dotnet workstation guest-vm plan --allow-elevation
dotnet workstation guest-vm apply --allow-elevation
dotnet workstation guest-vm token
dotnet workstation guest-vm token --credentials /home/example/.config/github-app
dotnet workstation guest-vm connect sandboxbr0 172.30.5.10 22
dotnet workstation remote plan --root ../machine-config/profiles/example-box
dotnet workstation remote apply --root ../machine-config/profiles/example-box
dotnet workstation podman prune
dotnet workstation podman prune --force
dotnet workstation gh-bridge -- pr list
dotnet workstation --help
```

`apply` of `ufw`, `lan-route`, `libvirt-network`, `ssh-listener`, `wsl conf`, `wsl journal`, `system-files`, `account`, `systemd-dropins`, `marker-files`, `cpu-packages`, and `guest-vm` needs `--allow-elevation`. `ufw plan` and `guest-vm plan` need it too, because ufw prints its rules and
the provider of the guest answers only to root. `libvirt-network plan` reads libvirt as the account; add `--allow-elevation` when the access rules of the host hide
networks or guests from the account. A plan runs `sudo -n`, which fails instead of asking for a password, and an apply can ask
for one. Each run that starts `sudo` ends with `sudo -k`, also after a failure or a cancellation, so no later program can elevate
with the cached credentials. This also drops credentials that `sudo` already had in the session.

The configuration decides which programs run, what root does, and where a secret goes. On Linux and macOS every command, also a plan, therefore
refuses it unless all of this is true:

- `.config/sharedkernel-workstation.json`, `.config`, and the root belong to your account or root, are not writable by the group or
  others, and are not links. Only the path that `--root` names may lead through links.
- Every directory above the root, up to `/`, belongs to your account or root and is not writable by the group or others. A sticky one,
  such as `/tmp`, is accepted when the root belongs to your account.

A checkout made with a umask of 002 is accepted when its group holds only your account, as on Ubuntu, and no access list gives another account a right. A group with other members is refused. In a user namespace where `/` belongs to `nobody`, the configuration is refused too.

On Linux the directories stay open while the file is read. On macOS they are checked by path, so an exchange of a directory between the check
and the opening of the file is not excluded. No test runs the check of macOS on macOS. Its code by path runs in the tests of
`SharedKernel.Packages` on Linux. On macOS the check sees only the owner and the permission bits, and not the entries of an access control list, which can let another account write.

On Windows every command has a similar rule: only your account, the administrators, and the system may be able to change the file, `.config`,
and the root, and none of them may be a link. The directories above the root are not checked there, because Windows lets every account create
directories on a drive. The directories are checked by path and do not stay open, so an exchange of one between the check and the opening
of the file is not excluded. Keep the checkout below your user profile. The tests of this rule run only on Windows.

In a terminal that is not elevated, `home-files`, `engine client`, and `power` take `--skip-access-check`, which reads the configuration on
Windows without this check. Use it only for a checkout whose access control list you cannot narrow. Another account that can change the file
then decides what `home-files` puts into your home directory, which includes programs and scripts that later run as you, such as a PowerShell
profile, and which engine and identity file `engine client` gives to Podman. The option is on the command line and never in the configuration,
because a file must not switch off its own check. No other command takes it, and in an elevated terminal none does: there it is an unknown
option. Outside Windows the three commands refuse it with exit code 2, because there the check always runs.

The rule covers only the configuration. The files below `--assets` are your own files, and neither `home-files` nor `converge` checks who can change them. The
configuration decides which of them goes where.

## Converge

`converge` runs the sections that the configuration declares, each like its own command, and installs what the package files of the same
root declare, in this order:

| Order | Step | Section | Needs first | Runs on |
| --- | --- | --- | --- | --- |
| 1 | `private-files` | `privateFiles` | | Every system |
| 2 | `ssh-client` | `sshClient` | | Linux and macOS |
| 3 | `authorized-keys` | `authorizedKeys` | | Linux |
| 4 | `home-files` | `homeFiles` | | Every system |
| 5 | `git-credentials` | `gitCredentials` | `home-files` | Linux |
| 6 | `wsl-conf` | `wsl.conf` | | WSL, as root |
| 7 | `wsl-journal` | `wsl.journal` | | WSL, as root |
| 8 | `externals` | `.config/sharedkernel-externals.json` | | Every system |
| 9 | `packages` | `.config/sharedkernel-packages.json` | `externals` | Every system |
| 10 | `externals-decoded` | `.config/sharedkernel-externals.json` | `packages` | Every system |
| 11 | `account` | `account` | `externals-decoded` | Linux, as root |
| 12 | `system-files` | `systemFiles` | `externals-decoded` | Linux, as root |
| 13 | `systemd-dropins` | `systemdDropIns` | `externals-decoded` | Linux, as root |
| 14 | `marker-files` | `markerFiles` | `externals-decoded` | Linux, as root |
| 15 | `cpu-packages` | `cpuPackages` | `externals-decoded` | Linux, as root |
| 16 | `ufw` | `ufw` | `externals-decoded` | Linux, as root |
| 17 | `lan-route` | `lanRoute` | `private-files`, `externals-decoded` | Linux, as root |
| 18 | `ssh-listener` | `sshListener` | `wsl-conf`, `externals-decoded` | Linux, as root |
| 19 | `libvirt-network` | `libvirtNetworks` | `externals-decoded` | Linux, as root |
| 20 | `dconf` | `dconf` | `externals-decoded` | Linux |
| 21 | `units` | `userUnits` | `home-files`, `externals-decoded` | Linux |
| 22 | `engine-server` | `engine.server` | | Linux |
| 23 | `engine-pipe` | `engine.pipe` | | Windows |
| 24 | `engine-client` | `engine.client` | `engine-pipe` | Every system |
| 25 | `engine-local` | `engine.local` | `home-files`, `externals-decoded` | Linux and macOS |
| 26 | `power` | `acPower` | | Windows, elevated |
| 27 | `hyperv-firewall` | `hyperVFirewall` | | Windows, elevated |
| 28 | `loopback-order` | `loopbackOrder` | | Windows, elevated |
| 29 | `dynamic-ports` | `dynamicPorts` | | Windows, elevated |
| 30 | `tailscale` | `tailscale` | | Windows |
| 31 | `fonts` | `fonts` | `externals-decoded` | Windows |
| 32 | `wsl-boot` | `wslBoot` | | Windows, elevated |

The first three steps and `git-credentials` run only when `documents` names the encrypted file or the vault item of their section. Without it such a section is named on the error
output and does not run, which does not change the exit code; run its own command then.

A step that fails or is blocked holds back only the declared steps that need it. A change that a plan only lists holds back nothing.
After an apply without a failure, `converge` reads every section again. When a later step or another program changed something back,
it names those sections and exits with 1. The output ends with the outcome of each section, and the highest [exit code](#exit-codes)
counts.

- **`converge plan` runs programs that the packages file chooses**: the `unless` program of every entry of `setup.commands` in
  `.config/sharedkernel-packages.json`, as your account. An apply runs them too, and the `run` program of an entry that is needed. The
  [packages tool README](../SharedKernel.Packages.Tool/README.md#setup-commands) describes when that is, and who may be able to change these programs.
- With `engine.pipe`, `converge plan` starts the WSL distribution when it is stopped, and can start `podman.service` in it. See
  [below](#engine-pipe).
- `converge` does not list available Homebrew upgrades, also with `brew.reportOutdated`: run `dotnet syspackages plan` for them.
  With a `serviceOwner` that is another account, only `dotnet syspackages apply --execute` lists them.
- `--allow-elevation` allows `sudo` for the steps that run as root, and lets `packages` install apt sources, apt keys, and packages of apt, flatpak,
  snap, and Nix as root. Without it a plan reads as your account, `ufw` is blocked, and an apply
  blocks each of these steps and still runs the others.
- `sudo` forgets its credentials before each step that runs as your account, so that no program there can elevate with them, and at the
  end. An apply also runs `sudo -k` before it starts `sops` or the program of the vault, and before and after each step of the packages, because Homebrew can start `sudo` itself, and after each setup command.
  When `sudo -k` fails, the steps of your account are blocked and `converge` exits with 2. This holds for `/usr/bin/sudo`. `sudo -k` does not run
  when that file does not exist, is a regular file without the set-user-ID bit, or no program can gain rights (`NoNewPrivs` in `/proc/self/status`),
  because it has nothing to forget then; a `sudo` that cannot be examined counts as one that can elevate. A `sudo` only in `/run/wrappers/bin`,
  `/usr/local/bin`, or `/opt/local/bin` is named on the error output and keeps its credentials: run `sudo -k` yourself before `converge` there.
  An apply can therefore ask for the password again when it reads `ufw` the second time.
- `--distribution` names the WSL distribution of `hyperVFirewall` and `wslBoot`. Without it these sections are blocked on Windows.
- Windows needs an elevated terminal for changes of `power`, `hyperv-firewall`, `loopback-order`, `dynamic-ports`, and `wsl-boot`, with or without `--allow-elevation`, and `engine-pipe` and `engine-client`
  refuse one. When a configuration declares both kinds, run `converge` once in each terminal; each run exits with 2 for the
  steps that it refuses.
- `--assets` names the directory that the sources of `homeFiles` are below, as for the command `home-files`. Without it they are below the root.
  The option changes no other step: `system-files` and `ssh-listener` take their sources from the root.
  The source of a `git-credential` file decides which program gets the credentials. When `gitCredentials` or a step of root runs in the same `converge`, protect the
  assets directory like the root: no other account may be able to change it.
- The sources of `home-files` are your own files, and nothing checks who can change them. What
  `homeFiles`, `privateFiles`, `sshClient`, or `authorizedKeys` writes must therefore not be a source of `systemFiles` or the `hardening` file of
  `sshListener` in the same configuration, also not through a link or another spelling: `system-files` or `ssh-listener` is blocked then, also as its own command.
  One value is an exception: root gets the prefix in the `prefixFile` of `lanRoute`, which `privateFiles` can deliver, as an argument of `nmcli`. See
  [the local network beside an overlay network](#the-local-network-beside-an-overlay-network) for why that is safe.
- `--secrets-root` names the root of the encrypted files, `--identity` the age identity file of an apply, and `--device` this device; see
  [Documents](#documents).
- Every program that runs as root gets `DEBIAN_FRONTEND=noninteractive`, which `cpu-packages` needs.
- A change of `wsl-conf` needs a restart of the distribution. Restart it and run `converge` again when a later step needs systemd.

A section of another operating system, or of WSL on another Linux host, is named on the error output and does not run. It does not change the exit code.
`guestVm` and `remote` never run in `converge`, which names them on the error output: run `guest-vm apply` for the first one, and `remote` on another computer for the second one.
`podman prune`, `gh-bridge`, `git-keyring`, `git-token-file`, and `wsl health` are no steps, and `converge` does not mention them.

### Documents

`documents` maps `privateFiles`, `sshClient`, `authorizedKeys`, and `gitCredentials` to an encrypted SOPS file or to a [vault item](#vault-items). The rules for the recipients of a file come from
`.config/sharedkernel-secrets.json` below the same `--secrets-root`, which is the root of the repository without the option. That file, each
encrypted file, and every directory from the secrets root down to them must fulfil the same rule about owners and permissions as the
configuration of this tool, because the recipients of a file do not tell who wrote it. On Windows nothing above the secrets root is checked, and
the directories are checked by path, so an exchange of one between the check and the opening of the file is not excluded. The name of an encrypted file must match `*.sops.*`, and its path must have at most 1024
characters.

| | `plan` | `apply` |
| --- | --- | --- |
| Checks the recipients of each file against its rule | yes | yes |
| Starts `sops`, and needs `--identity` | never | once for each file |
| `private-files` | Compares the SHA-256 of the encrypted file, its `member`, and the delivered files with the last delivery | Compares every value |
| `git-credentials` | Compares the SHA-256 of the encrypted file and its `member` with the last delivery, and asks Git whether it still has each credential | Compares every value |
| `ssh-client`, `authorized-keys` | `not compared, needs the document` | Compares every value |
| Any of them with a vault item | Compares every value | Compares every value |

- A step that a plan does not compare counts as a difference, so the plan exits with 1.
- An apply checks and decrypts every file, and reads every document, before the first step. When a file has other recipients, the identity does
  not match, the file changes meanwhile, or a document is not valid or lacks a value that `privateFiles` or `gitCredentials` declares, `converge` changes nothing and exits with 2.
- The file of `--identity` must be a regular file of your account that no other account can use, and not a link. On Windows the administrators
  and the system may have access.
- `converge` blocks the four steps in an elevated process and starts neither `sops` nor the program of the vault there. Run it without administrator rights.
- `authorizedKeys` needs `--device`, also for a plan. An apply refuses the document of another device, and so does a plan that reads it from the vault.
- `member` has 1 to 8 names with `.` between them, and an empty name is refused. A `.` always separates two names, so a member whose own name
  has a `.` cannot be selected, also at the top level: rename it, or put it into its own file. A path that leads to nothing stops the apply with
  a message that has the declared path and nothing of the document.
- The decrypted text goes only to the steps, never to an argument, an environment variable, or a temporary file. `converge` overwrites
  the decrypted bytes before the first step, except the documents of `privateFiles` and `gitCredentials`, whose bytes it overwrites when the run ends, also after a
  failure or a cancellation. The parsed hosts and public keys stay in memory until the process ends. No message quotes a value of a document. The .NET runtime can still hold
  copies of single values, as [the library](../../src/SharedKernel/SharedKernel.Secrets/README.md#what-net-cannot-guarantee) describes.

`documents` has no entry for a private key of `engine.client` or for the secret of `wsl health`. Deliver either as a file of `privateFiles`, which
runs before the engine steps.

### Packages

The [release assets](../SharedKernel.Packages.Tool/README.md) and packages take part when their file exists below the root, and both files
must fulfil the rule about owners and permissions, also on Windows. A failed asset holds back the packages, and with them the later sections that name `externals-decoded`
above. These need the last step of the packages that takes part: `externals-decoded` when both files exist, and else `packages` or `externals`. An asset whose content needs `xz` or `bzip2` waits when that program is missing: `externals-decoded` installs it after the
packages. Without a declared format only the download tells, so `externals` names such an asset too. Changes inside these steps do not depend on each other, so one failure does not stop the others.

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
  "loopbackOrder": {
    "preferIpv4": true
  },
  "dynamicPorts": {
    "start": 49152,
    "count": 16384
  },
  "tailscale": {
    "unattended": true
  },
  "fonts": {
    "files": ["AppData/Local/Microsoft/Windows/Fonts/Example.ttf"]
  },
  "wslBoot": {
    "task": "example-boot"
  },
  "ufw": {
    "rules": [
      { "port": "8443/tcp", "action": "allow", "aliases": ["ExampleWeb"] },
      { "port": "9000/tcp", "action": "allow", "from": "192.0.2.0/24" }
    ]
  },
  "lanRoute": {
    "prefixFile": ".config/example/lan-prefix",
    "overlayTable": 77,
    "overlayDevice": "overlay0",
    "priority": 5000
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
  },
  "homeFiles": {
    "variables": { "editor": "vi" },
    "files": [
      { "source": "bin/example.sh", "target": ".local/bin/example", "kind": "managed", "executable": true, "alias": "ex" },
      { "source": "example/settings.json", "target": ".config/example/settings.json", "kind": "merge-json" },
      { "source": "git/defaults", "target": ".config/example/git-defaults", "kind": "managed" },
      { "source": "git/helper", "target": ".config/example/git-helper", "kind": "git-credential" },
      { "source": "git/reset", "target": ".config/example/git-reset", "kind": "managed" },
      { "source": "git/defaults", "target": ".config/git/config", "kind": "git-home" },
      { "source": "example/profile.ps1", "target": ".config/example/profile.ps1", "kind": "powershell-profile" }
    ],
    "linkDirectory": ".local/bin",
    "links": [{ "name": "example-tool", "target": "/opt/example/bin/tool", "mayBeMissing": true }],
    "git": {
      "recovery": ".example-recovery",
      "defaults": ".config/example/git-defaults",
      "identity": ".config/example/git-identity",
      "credentials": [
        { "address": "https://git.example.invalid", "helper": ".config/example/git-helper", "reset": ".config/example/git-reset" }
      ],
      "signingKeys": ["~/.ssh/id_example.pub"]
    }
  },
  "privateFiles": {
    "receipt": ".local/state/example/private-files.json",
    "files": [
      { "target": ".config/example/git-identity", "format": "git-identity", "member": "git", "signingKeys": ["~/.ssh/id_example.pub"] },
      { "target": ".config/example/token", "format": "raw", "member": "service.token" },
      { "target": ".config/example/app.json", "format": "json-member", "member": "app.key", "name": "apiKey" }
    ]
  },
  "gitCredentials": {
    "receipt": ".local/state/example/git-credentials.json",
    "credentials": [
      { "address": "https://forge.example", "userName": "example", "member": "service.token" }
    ]
  },
  "sshClient": {
    "fragment": "example.conf",
    "knownHosts": "example_known_hosts"
  },
  "authorizedKeys": {
    "marker": "# Example authorized_keys v1",
    "recovery": ".example-key-recovery"
  },
  "sshListener": {
    "port": 2222,
    "account": "example",
    "hardening": "ssh/10-hardening.conf"
  },
  "engine": {
    "server": { "forbiddenUnits": ["example-relay.service"] },
    "client": {
      "connection": "example",
      "user": "example",
      "host": "127.0.0.1",
      "port": 2222,
      "socketPath": "/run/user/1234/podman/podman.sock",
      "identityFile": "~/.ssh/id_example",
      "makeDefault": true
    },
    "pipe": {
      "distribution": "Example",
      "name": "docker_engine",
      "retiredDockerHosts": ["tcp://127.0.0.1:1234"]
    },
    "local": {
      "docker": "/opt/example/bin/docker",
      "socketPath": "/var/run/docker.sock",
      "owner": "engine",
      "group": "engine-users",
      "mode": "660",
      "composePlugin": "~/.docker/cli-plugins/docker-compose",
      "minimumComposeVersion": "2.18"
    }
  },
  "wsl": {
    "conf": { "boot": { "systemd": "true" } },
    "journal": { "SystemMaxUse": "1G", "MaxRetentionSec": "30d" },
    "health": {
      "processors": 8,
      "minMemoryKiB": 15000000,
      "maxMemoryKiB": 17000000,
      "notifyAddress": "https://notify.example.invalid/topic",
      "notifyUser": "example"
    }
  },
  "systemFiles": {
    "files": [{ "source": "etc/example-greeter", "target": "/etc/dconf/db/example.d/50-greeter" }],
    "updateDconf": true
  },
  "dconf": {
    "settings": { "/org/example/theme": "'dark'", "/org/example/size": "5" }
  },
  "account": {
    "loginShell": "/usr/bin/zsh",
    "groups": ["render", "docker"],
    "acknowledgedGroups": ["docker"]
  },
  "systemdDropIns": {
    "files": [
      {
        "unit": "tmp.mount",
        "name": "50-example.conf",
        "settings": { "Mount": { "Options": "mode=1777,strictatime,nosuid,nodev,size=25%" } }
      },
      {
        "unit": "user.slice",
        "name": "50-example.conf",
        "settings": { "Slice": { "MemoryHigh": "80%" } }
      }
    ],
    "acknowledgedUnits": ["user.slice"]
  },
  "markerFiles": {
    "paths": ["/etc/containers/nodocker"]
  },
  "cpuPackages": {
    "vendors": { "GenuineIntel": "intel-microcode", "AuthenticAMD": "amd64-microcode" }
  },
  "remote": { "host": "example-box", "directory": ".local/share/machine-config" },
  "guestVm": {
    "provider": "incus",
    "name": "sandbox",
    "cpus": 4,
    "memory": "8GiB",
    "storage": {
      "rootSize": "40GiB",
      "persistentMount": "/persist",
      "volume": {
        "volumeGroup": "vg0",
        "logicalVolume": "sandbox",
        "size": "100GiB",
        "mapper": "sandbox-vm",
        "keyFile": "/etc/sandbox-vm/luks.key"
      }
    },
    "network": { "bridge": "sandboxbr0", "address": "172.30.5.1/24" },
    "proxy": {
      "port": 3128,
      "allowedDomains": ["packages.example.org", "*.cdn.example.org"],
      "domainFiles": [{ "file": "files/policy.json", "member": "allowedDomains" }]
    },
    "guest": {
      "user": "worker",
      "cloudInit": "files/cloud-init.yaml",
      "includes": [
        {
          "variable": "vendorKey",
          "source": "files/vendor.asc",
          "sha256": "0000000000000000000000000000000000000000000000000000000000000000",
          "indent": 8
        }
      ]
    },
    "access": { "directory": "~/.config/sandbox-vm" },
    "token": {
      "repositories": ["example-repo"],
      "permissions": { "contents": "write", "metadata": "read" },
      "guestFile": "/persist/worker/token"
    },
    "incus": { "image": "images:debian/13/cloud", "pool": "sandbox", "acl": "sandbox" }
  },
  "documents": {
    "privateFiles": { "file": "hosts/example.sops.json", "member": "applications" },
    "sshClient": { "file": "hosts/example.sops.json", "member": "sshHosts" },
    "authorizedKeys": { "file": "hosts/example-keys.sops.json" },
    "gitCredentials": { "file": "hosts/example.sops.json", "member": "applications" }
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
| `hyperVFirewall.remoteAddresses` | The ranges of the peers in CIDR notation, at least one. Name each trusted network, such as an overlay network and a local network. A range such as `192.168.0.0/24` also matches a foreign network that uses the same addresses. |
| `hyperVFirewall.rules` | `protocol` is `TCP` or `UDP`, and `port` a port or a range such as `8000-8010`. An existing rule with one of the `acceptedDisplayNames` and without an address scope is taken over. A rule with the declared `displayName` gets the declared scope, also in place of one that was set by hand. |
| `hyperVFirewall.localAddressCommand` | An absolute program and its arguments. It prints the addresses of the host in the declared ranges, one in each line, and the rules hold only for these. Optional: without it, or with an empty list, they hold for every address of the host, which suits an address that a router assigns and can change. |
| `loopbackOrder.preferIpv4` | `true` makes Windows prefer 127.0.0.1 to ::1 for `localhost`. No other value is valid: leave the section out to keep the order. See [below](#the-order-of-localhost-on-windows). |
| `dynamicPorts` | `start` is the first port, from 1025, and `count` the number of ports, from 255. The last port is at most 65535. See [below](#the-dynamic-tcp-ports-of-windows). |
| `tailscale.unattended` | `true` keeps Tailscale connected while nobody is signed in. No other value is valid: leave the section out to keep the mode. See [below](#tailscale-without-a-signed-in-user). |
| `fonts.files` | The `.ttf` files that Windows offers to the programs of your account, relative to the home directory. Each file name is used once. See [below](#fonts-of-the-account-on-windows). |
| `wslBoot.task` | The name of the scheduled task. See [below](#a-wsl-distribution-that-starts-with-windows). |
| `ufw.rules` | `port` is a port or a range with its protocol, such as `8000:8010/udp`; `action` is `allow`, `limit`, `deny`, or `reject`. `aliases` are the service names and application profiles that mean the same port. `from` limits the rule to an IPv4 network without host bits; without it the rule is for traffic from anywhere, also over IPv6. |
| `lanRoute` | `prefixFile` is a private file below the home directory with the prefix of the local network. `overlayTable` is the number of the routing table that the overlay network fills, `overlayDevice` its network interface, and `priority`, from 1 to 32765, the place of the added rule, before the rule for that table. All four are required. See [below](#the-local-network-beside-an-overlay-network). |
| `libvirtNetworks` | `connection` is a local system connection, and `stopped` names the networks that do not run and do not start by themselves. |
| `podmanPrune` | The least age, and the kinds in order: `container`, `image`, `network`, `volume`. |
| `gitHubCliBridge` | `host` is the only host that is served. `credentialCli` holds the login and runs every `gh auth` command, and `cli` runs all others. `shim` is the script that starts the bridge, which neither program may be. Paths are absolute or start with `~/`. |
| `homeFiles.files` | `source` is a path below `--assets`, and `target` a path below the home directory. The next section describes `kind`. `executable` is only for `managed`. `alias` is the name of a link beside the target that leads to it. |
| `homeFiles.variables` | The variables of `template`, `json-settings`, and `codex-settings` files. `home` is always the home directory, and `runtimeDirectory` always the runtime directory of the account. Neither can be declared. See [below](#runtime-directory). |
| `homeFiles.links` | Symbolic links in `linkDirectory`, a path below the home directory. `target` is an absolute path or a path below that directory. `mayBeMissing` creates the link also while nothing exists there. See [below](#links). |
| `homeFiles.git` | What the kinds for Git share. `recovery` starts the names of the directories beside each Git configuration that keep the journal and the replaced versions, and `keptVersions` is how many versions stay in each, from 1 to 1000 (default: 10). `defaults`, `identity`, and `helper` and `reset` of each entry of `credentials` are the included files below the home directory. `credentials` has one entry for each address that gets a managed helper; `address` is the only address that the helper of the entry serves, and no two entries share an address or a file. `signingKeys` are paths of public keys that start with `~/`; the first one that exists is used, or else the last. |
| `privateFiles` | `receipt` is the file that records the last delivery. In `files`, `target` is a path below the home directory, `format` is one of the formats [below](#private-files), and `member` leads to the value with `.` between the names. |
| `gitCredentials` | `receipt` is the file that records the last delivery. In `credentials`, `address` is `https://` and a lowercase host, with a port at most, `userName` is the user name of the credential, and `member` leads to its password with `.` between the names. An address has each user name once. See [below](#git-credentials). |
| `sshClient` | File names in `.ssh` that only this command writes: `fragment` gets the host blocks, and `knownHosts` the pinned host keys. |
| `authorizedKeys` | `marker` starts the comment line before the managed entries, and `recovery` names the directory in `.ssh` that keeps the journal and every replaced file. Keep both values: with another marker the earlier managed entries count as your own and stay. |
| `sshListener` | `port` is the TCP port, and `account` the account that runs the command and may log in. `hardening` is a file of server settings below the root, in which `{account}` and `{port}` get the declared values. |
| `engine.server` | `forbiddenUnits` names the units of the user manager, with their suffix, that must neither run nor start by themselves, such as one that offers the engine on the network. Optional. |
| `engine.client` | `connection` is the name of the Podman connection. `user`, `host`, and `port` (default: 22) reach the SSH server; `host` is a name or an address without brackets. `socketPath` is the absolute path of the API socket there, and `identityFile` the private key, as an absolute path or one that starts with `~/`. With `makeDefault` Podman uses the connection without a selection. |
| `engine.pipe` | `distribution` is the WSL distribution of the same host that has the engine. `name` is the name of the pipe (default: `docker_engine`, which the Docker CLI and Testcontainers use without a setting). `retiredDockerHosts` lists the exact former values of your variable `DOCKER_HOST` that `apply` removes. The section needs `engine.client` with `host` `127.0.0.1` or `::1` and a `user` other than root, and uses its `user`, `host`, `port`, `socketPath`, and `identityFile`. |
| `engine.local` | `docker` is the absolute path of the Docker CLI, and `socketPath` the one of the API socket of the engine. `owner`, `group`, and `mode` are what the socket must have; `mode` has three octal digits, of which the first is not 0 and the last is 0. `composePlugin` is the file of the Compose plugin that the CLI must use, as an absolute path or one that starts with `~/`, and `minimumComposeVersion` the oldest version that is enough. All are required. See [below](#engine-local). |
| `wsl.conf` | Keys of `/etc/wsl.conf` by section. Every value is text. |
| `wsl.allowBootCommand` | `true` permits `boot.command`, which WSL runs as root at every start, and keys of `boot` that this command does not know. Without it they are refused. |
| `wsl.allowRootUser` | `true` permits root as `user.default`. Without it that is refused. |
| `wsl.journal` | `SystemMaxUse`, `SystemKeepFree`, `SystemMaxFileSize`, `SystemMaxFiles`, the same four with `Runtime`, `MaxRetentionSec`, and `MaxFileSec`. A size ends in `K`, `M`, `G`, or `T`, and a time in `s`, `min`, `h`, `d`, or `w`. |
| `wsl.health` | `processors` is the exact number, and the memory is compared with `MemTotal` of `/proc/meminfo`. `notifyAddress` is an `https` address without user information, query, and fragment. It must not name an address of a loopback, private, shared, or link-local range, or one that NAT64 or 6to4 translates. A name must have a dot and must not end in `.localhost`, `.local`, `.internal`, or `.home.arpa`. `notifyUser` is the user that a password is for. Both are optional, because [the document on standard input](#wsl) can have them. |
| `systemFiles` | `source` is a path below the root, and `target` a path below `/etc`. `updateDconf` runs `dconf update` after a change, which keyfiles below `/etc/dconf/db` need. `otherTargets` names the exact targets that do not belong to dconf. |
| `dconf.settings` | The value of each key in the text form that `dconf read` prints. A text keeps its quotes, as in `"'dark'"`. |
| `account` | `loginShell` is an absolute path that `/etc/shells` lists, and `groups` are groups that your account becomes a member of. `acknowledgedGroups` repeats each of them except for two that are harmless. |
| `systemdDropIns.files` | `unit` is the exact name of a unit, `name` a file name that ends with `.conf`, and `settings` the values by section and key. |
| `systemdDropIns.acknowledgedUnits` | Repeats each unit of `files` that can lock you out or switch a protection off. |
| `markerFiles.paths` | `/etc/containers/nodocker`, `/etc/cloud/cloud-init.disabled`, or both. |
| `documents` | Only for `converge` and `authorized-keys match`. For `privateFiles`, `sshClient`, `authorizedKeys`, and `gitCredentials`: `file` is the path of an encrypted `.json` file below `--secrets-root`, and `member` leads to the member whose value is the document, with `.` between the names of nested members, as in `machines.sshHosts`. Without `member` the whole file is. `vaultItem` names an item of the password vault instead of `file`, and `wholeItem` selects the whole item and not only its note. See [below](#documents). |
| `cpuPackages.vendors` | `intel-microcode` or `amd64-microcode` by the `vendor_id` of `/proc/cpuinfo`. |
| `guestVm.provider`, `name`, `cpus`, `memory` | `provider` is `incus`, the only one. Sizes are whole gibibytes, such as `8GiB`. |
| `guestVm.storage` | `rootSize` is the disk of the system, and `persistentMount` the directory in the guest that survives when the guest is created again. Exactly one of two says where the disks are: `volume` is a logical volume that the command creates in an existing volume group and encrypts, and `source` an existing block device below `/dev` that nothing uses and that has no signature, which the command does not encrypt. `keyFile` is a file in a directory below `/etc`, and not in a place that `systemFiles` refuses. |
| `guestVm.network` | `bridge` has at most 15 characters. `address` is a private address with `/24` for a new bridge; without it the provider chooses one. `guestHostNumber` (default: 10) is the last number of the address of the guest. |
| `guestVm.proxy` | The `port` of the proxy, and the only domains that the guest reaches, on port 443. `*.` before a name allows its subdomains and the name itself. The list cannot stop a guest that speaks another protocol, or names another server in TLS, on port 443 of an allowed host. `domainFiles` takes more from a property of a JSON file below the root. |
| `guestVm.guest` | `user` is the account that the host logs in to, `cloudInit` a [template](#cloud-init-data) below the root, `sshPort` (default: 22) the port of its SSH server, and `firstBootMinutes` (default: 5) how long an apply waits for the first start. Each of `includes` puts a file below the root in the place of `variable`, only with exactly this `sha256`, with `indent` spaces before each line; with `isTemplate` the built-in variables work in the file too. |
| `guestVm.access.directory` | Required, without a default. A directory below the home directory with the SSH key of the host for the guest and the recorded host key of the guest. |
| `guestVm.token` | Optional, for `guest-vm token`: the names of the repositories without their owner, at least one, the `permissions` with `read` or `write`, and the absolute path in the guest. The permissions can be only `contents`, `pull_requests`, `issues`, `metadata`, `statuses`, `checks`, and `actions`. |
| `guestVm.incus` | The `image` with the name of its server, the storage `pool`, and the network `acl`. With `fingerprint`, the full SHA-256 of an image, only that image is used. Without it the server of the image decides, and a run that creates the guest says so in a note. |
| `remote` | `host` is the machine as your SSH configuration names it, without a user. `directory` is where its files go, relative to the home directory of the login there. |

## Vault items

A [document](#documents) can be the note of an item in the password vault of your account instead of an encrypted file. `.config/sharedkernel-vault.json` below the root
of the repository names the program that reads the vault. It must have the commands `unlocked`, `list --fields id,name`, and `get` of
[rbw](https://github.com/doy/rbw):

```json
{ "version": 1, "program": "~/.cargo/bin/rbw" }
```

On Windows the program runs in a distribution of the Windows Subsystem for Linux. `~/` is then the home directory of the default user of that
distribution, who must not be root:

```json
{ "version": 1, "program": "~/.cargo/bin/rbw", "distribution": "Example" }
```

`documents` then names the items:

```json
"documents": {
  "privateFiles": { "vaultItem": "private files example-desk" },
  "gitCredentials": { "vaultItem": "example login", "wholeItem": true }
}
```

- `vaultItem` is the exact name. The vault must have exactly one item with it, which is then read by its id. The document is the note of the item, or with `wholeItem` the JSON text
  that `get --raw` prints, whose members, such as `data.password`, `gitCredentials` and `privateFiles` can name.
- **A plan reads the vault too**, because the program tells no version of an item, so only the values show a change. The last delivery is recorded as
  `vault`.
- A locked vault, or one whose agent does not run, stops `converge` before the first step with [exit code](#exit-codes) 3 and changes nothing. The tool never
  unlocks the vault. Run `rbw unlock` and start the command again.
- A document that is not valid, lacks a declared value, or is for another device stops a plan too, with exit code 2.
- `private-files status` and `git-credentials status` cannot tell that an item changed, because every delivery is recorded as `vault`. Use `converge plan`.
- The tool asks `unlocked` before it reads each item, because the other commands of the program ask for the password of a locked vault. When the vault locks itself
  between that question and the read, the program can still try to ask. It gets no standard input, display, or terminal to ask on, and ends after a minute.
- The program gets to know every secret, so its configuration must fulfil the rule about owners and permissions of the encrypted files. The program starts by
  its path, with a search path of its own directory, `/usr/local/bin`, `/usr/bin`, and `/bin`, where it must find its agent. On Linux and macOS it gets only `HOME`,
  `XDG_RUNTIME_DIR`, and `TMPDIR` besides that, so `RBW_PROFILE` and `XDG_CONFIG_HOME` have no effect. Nothing checks who can change the program file itself:
  keep it where no other account can write.
- An apply runs `sudo -k` before the program starts. A plan and `authorized-keys match` do not, so run `sudo -k` yourself first when a program of your account must not find
  cached credentials of `sudo`.
- `--identity`, `--secrets-root`, and `.config/sharedkernel-secrets.json` are not needed when no section names an encrypted file.
- The value goes through a pipe, never into an argument, an environment variable, or a file of its own.

## The local network beside an overlay network

An overlay network can advertise the prefix of the local network, so that devices elsewhere reach it. A host that is on the local network
itself then sends its local traffic through the overlay network. `lan-route` adds a routing rule that prefers the main table for this prefix, so the
traffic stays on the link. The rule is stored in the active NetworkManager connection of the link.

A connection can serve several networks: the default wired connection matches every Ethernet network, and one Wi-Fi name can exist at several places. The
rule is active on all of them. It therefore ends with `suppress_prefixlength` and the length of the prefix minus one, such as 23 for a `/24`. That skips every
route of the main table that is wider than the prefix: the default route, and a route for `10.0.0.0/8` that a network hands out. On such a network the rule decides nothing, and
the traffic still goes to the overlay network. Without that limit it would go unencrypted to the gateway of that network.

What remains is a network that hands out a route for exactly the prefix or for a part of it. While the host is there, that network takes this traffic.

The limit needs NetworkManager 1.20 or later. An older one refuses the rule: `nmcli connection modify` fails, `apply` exits with 1, and nothing is changed.

`prefixFile` holds one line with the prefix, such as `192.168.7.0/24`, and nothing else. Deliver it with `privateFiles` in the format `raw`, so that the
prefix is not in the repository. The command plans a change only when all of this is true:

- A routing rule selects `overlayTable`, and that table has a route for exactly this prefix through `overlayDevice`.
- The main table has exactly this prefix on the link of one other interface, and that interface has an address in it.
- NetworkManager has an active connection for that interface.

| State | `plan` | `apply` |
| --- | --- | --- |
| The host is not on the local network, or the overlay network does not advertise the prefix | 0 | 0 |
| `prefixFile` does not exist, such as before the first delivery; a note says so | 0 | 0 |
| `prefixFile` is empty or has only a line break: this host has no local network | 0 | 0 |
| `nmcli` does not exist, NetworkManager does not run, or it has no active connection for the interface; a note says so | 0 | 0 |
| The rule is missing in the connection or in the kernel | 1 | 0 after the change |
| The network changed after the plan, or another rule took the `priority`; nothing is changed | | 1 |
| NetworkManager refused the rule or did not keep it, or the network changed during the change | | 1 |
| The rule exists without that `suppress_prefixlength` or with another number, stored in the connection or active in the kernel; the error names the commands that remove it | 2 | 2 |
| Another rule has the `priority` in the kernel or in the connection, also one for another prefix | 2 | 2 |
| A rule for `overlayTable` comes before the `priority`, or the prefix is on several links | 2 | 2 |
| `prefixFile` is a link, is not private to your account, or holds something else than such a prefix | 2 | 2 |

- The local network is recognized only by its prefix. An apply on another network with the same prefix stores the rule in the connection of that network too.
- The rule is for the whole prefix. A wide one, such as `/8` or `/16`, also takes the traffic of more specific routes inside it from the overlay network while the host is on the local network.
- The command never changes or removes another rule, and it does not remove its own. When the prefix or the `priority` changes, remove the old one with
  `sudo nmcli connection modify uuid <uuid> -ipv4.routing-rules "<rule>"` and `sudo nmcli device reapply <interface>`. `nmcli -g ipv4.routing-rules connection show uuid <uuid>` prints the rules.
- The rule with another `suppress_prefixlength` or none is found in the connection only while that connection is active on the local network. In the kernel it is found on every network, except when
  this host has no `prefixFile` or an empty one.
- Two runs at the same time are not locked against each other. `nmcli` replaces an equal rule instead of adding a second one, so they normally leave one rule. When a connection
  has the rule twice in another way, both commands exit with 2: run the first command above once, which removes one of the two, and then the second one.
- Everything is read as your account. Only two programs run as root: `nmcli connection modify uuid <uuid> +ipv4.routing-rules "priority <priority> to <prefix> table 254 suppress_prefixlength <length - 1>"`,
  and `nmcli device reapply <interface>`.
- The prefix is the only value from a delivered file that reaches root. No program starts before the file passes this check: a private IPv4 network of
  RFC 1918 in canonical CIDR notation, from `/8` to `/30`, without host bits. The interface and the UUID are checked before they are used too. A program of your
  account that changes the file can at most make root prefer the main table for another private network that this host is on and that the overlay network advertises.
- The output and the errors do not show the prefix. It is in the arguments of `ip` and `nmcli`, which other accounts can see while the programs run, and `sudo` writes
  its commands to the log of the system.
- `overlayTable` must have no name in the `rt_tables` files of iproute2, because `ip` prints that name instead of the number, and the command then finds no rule for the table.

## Home files

| Kind | Target | Permissions |
| --- | --- | --- |
| `managed` | A copy of the source. | Readable by others; executable with `executable` |
| `private` | A copy of the source. | `0600`; on Windows only your account is in the access control list |
| `create` | A copy of the source, written only when the target is missing. | `0600` |
| `template` | The source with every `{{name}}` replaced by the variable. An unknown variable is an error. | Readable by others |
| `merge-json` | The installed JSON object with the members of the source. Other members stay, and a member that is an object is replaced as a whole. | `0600` |
| `json-settings` | The installed JSON object with the [declared members and list entries](#agent-settings) at any depth. Everything else stays. | `0600` |
| `codex-settings` | The installed TOML settings of Codex with the [declared settings](#agent-settings). Every other line stays. | `0600` |
| `line` | The installed text with the one line of the source, added at the end when no line equals it. | Kept, but the group and others cannot write |
| `terminal-settings` | The settings of [Windows Terminal](#windows-terminal) with the ones of the source. | `0600` |
| `powershell-profile` | A copy of the source, which the [PowerShell profile](#powershell-profile) runs with one line. | Readable by others; those of the profile are kept, but the group and others cannot write |
| `git-home` | The global [Git configuration](#git-configuration) with managed includes. | `0600` once the content changes |
| `git-template` | Like `template`, with the variable `gitSigningKey`, for a Git configuration that the source replaces. | `0600` once the content changes |
| `git-include` | The installed Git configuration with the source at its start. | `0600` once the content changes |
| `git-credential` | A copy of the source, which sets only the credential helper of the `address` of the entry of `git.credentials` whose `helper` is the target. | Readable by others |

`home-files` reads every source and target before the first change. It stops there when a target is a link, a directory, a file of
another account, or a file with several names, when a directory on the way is a link, and when others can write to such
a directory. It compares a file with what it read right before it replaces it, and keeps a file that changed. A target with the right
content and wider permissions is corrected. A name that a link needs and that is already taken stays, and stops the command.

The targets `.ssh`, `.ssh/config`, and `.ssh/authorized_keys*` are refused, because they belong to the commands below. A second name
that an interrupted run left on a file is removed; any other hard link stops the command.

A file that is no longer declared stays. `merge-json` and `json-settings` do not keep the formatting of an installed
JSON file that changes, and refuse one with comments, trailing commas, a byte order mark, or bytes that are not UTF-8.

A line that starts with `home-files: note:` on the error output says something that you should know and that the command does not
change. It does not change the exit code.

### Links

A link or an alias must lead to a file or a directory that exists, or to one that the same `homeFiles` creates, also when other links of that section are on the way. Otherwise
`home-files` stops in a plan and an apply, names the link and its target, and writes nothing. This also holds for a link that is already installed. Two links that lead to each other lead to nothing.

`"mayBeMissing": true` turns the check off for one link. Declare it for a program that something else installs later: `converge` runs `externals` and `packages` after
`home-files`, so on a new computer a link to such a program needs it. When a second link leads to the first, each needs its own.

### Runtime directory

`{{runtimeDirectory}}` stands for the private runtime directory of the account, such as `/run/user/1234` on Linux with systemd.

On Linux and macOS its value is `XDG_RUNTIME_DIR`:

- When the variable is not set or empty, a file that uses `{{runtimeDirectory}}` stops `home-files`, in a plan and an apply, and nothing is written. An entry of a list is not
  left out, because an apply replaces the whole list of a member in `set` and would remove an installed denial. macOS does not set the variable, so set it
  there yourself before you use such a file.
- When it is set, it must name an existing directory that belongs to your account and has the permissions `0700`. On Linux no part of the path may be a symbolic link. The text
  must be the path itself: absolute, without `/` at its end, an empty part, `.`, `..`, a control character, or one of `* ? [ ] { }`. Any
  other value stops `home-files`, also when no file uses the variable.

Windows has no such directory, and `XDG_RUNTIME_DIR` is not used there:

- In `json-settings` and `codex-settings`, each entry of a list that uses `{{runtimeDirectory}}` is always left out, also when it uses it inside an object such as
  `{ "$existing": "{{runtimeDirectory}}/example" }`. A note names the settings file.
- Any other use stops the command, such as one in a `template` or in a member that is not in a list.

### Git configuration

`git-home` manages `.config/git/config`, which Git reads before `.gitconfig`. Its source is the file that the first include leads to, so
errors in it are found before the configuration changes. Every setting of the configuration stays as it is, and the includes stand
around it:

- `git.defaults` comes first, so your own settings win over it.
- `git.identity` comes before your settings. A `[user]` section at the start of the file keeps its name and address until the identity
  file exists, because Git ignores an include that is missing. After that the identity file wins.
- The `helper` of each entry of `git.credentials` comes last, so Git asks your own helpers first. Its `reset` clears the helpers of the
  system for the address; it stands before your settings when you have helpers of your own, and after them otherwise. Nothing is
  included for an address that a helper of yours already serves: that helper stays in use, Git never asks the managed one, and a note names the
  address and the file with the setting. A note also names each address where the order leaves a helper unused. No note has the value of a helper.
- A file of `git-credential` must name an executable by its plain absolute path, or start with `!~/` and a path below the home directory. A space of the path
  has a backslash before it, as in `/mnt/c/Program\ Files/Git/mingw64/bin/git-credential-manager.exe`, which the file itself writes
  with two backslashes; no other backslash is allowed. The program can be a file, an alias, or a link of the same `homeFiles` that is not
  installed yet. The path is compared without its empty, `.`, and `..` parts. A link or an alias counts as what it leads to, which must be such a file with `executable`, or an executable that exists. A link to a directory does not count.

`git-template` replaces a configuration that has a name or an address of its own only when `git.identity` has both, or when the source has
them itself. Otherwise it stops, so an identity is not lost.

The three kinds that change a configuration write under the lock file of Git. They stop while another
program has it, and remove it when the change ends, also when it fails. A run that is killed leaves `config.lock`, so Git refuses to change
the configuration until the next `apply` removes the lock. The newest `git.keptVersions` replaced versions stay in the recovery directory with the permissions `0600`, and each change removes the
older ones. A version can hold a secret, so remove it yourself when you withdraw one. A `rollback.*` file, which can hold a change of
another program, always stays. On Linux a record there names each exchange first. The next `apply`
finishes an interrupted one, and `plan` reports it.

Git runs only for questions about these files. It gets a cleared environment with the home directory, reads no configuration of the system
or of a repository, and has 30 seconds for each question. A message or a note never has the value of a helper, and shows `***` for the user, the password, or the token of an address.
To learn which helper Git would ask, it gets the keys of your credential settings, which can have a password, in a temporary file that only
your account can read. A helper of your own never runs for this. Git before version 2.32 ignores that file and would run your helpers, so
the command stops when Git is older or does not tell its version.

The file is in a new private `sharedkernel-workstation-*` directory, which is removed after the question. A run that is killed can leave one
such directory. On Linux and macOS it is in `XDG_RUNTIME_DIR` when that directory exists, and otherwise in the temporary directory; on Windows
always in the temporary directory. Elsewhere than on Windows the place must be a directory and no link, and either yours and not writable by
others, or yours or that of root with the sticky bit, as `/tmp` is on most Linux systems. Otherwise the command stops and asks no question
about a helper. The caches of `pwsh` follow the same rules.

- On macOS `/tmp` is a link, so the command stops when `TMPDIR` is not set.
- It also stops when the directory belongs to an account that is neither root nor yours. Set the variable that the message names to a
  directory of yours.
- The directories above it are not checked. A directory below one that others can change is not safe.

### PowerShell profile

`powershell-profile` copies the source to the target, a script that only this command writes. The profile gets one line that runs it, and
everything else in the profile stays as it is, with the encoding, the line endings, and a missing last line end:

```powershell
. '/home/example/.config/example/profile.ps1'
```

- The target ends with `.ps1` and is not below a directory named `Documents`, because Windows can redirect that one to a network share or to
  OneDrive. At most one file can have this kind.
- `pwsh` names the file that it reads as the profile, also when the documents are redirected. This is the only file that can be outside the home
  directory. It must be `PowerShell/Microsoft.PowerShell_profile.ps1` in an absolute directory. The profile, and each directory on the way,
  must not be a link. On Windows `pwsh` is asked only when the home directory is the one of the account; a note says when it is not.
- The line is there already when a statement of the profile, outside any block, dot-sources the plain or quoted absolute path of the script before
  the script ends. The command does not run the profile, so a path with a variable, such as `"$HOME/profile.ps1"`, does not count, and
  neither does a line inside an `if`. Such a profile gets the line too, and runs the script twice: remove your own line.
- The line is put before the first statement that ends the script. PowerShell must be able to parse the profile before and after the change.
- `pwsh` gets a cleared environment with the few variables that it needs, and loads only its own modules. Only `DOTNET_ROOT` comes from
  your environment, because PowerShell that is installed as a .NET tool can need it.
- On Linux and macOS two paths are the same script when they lead to the same file. When a file is missing, and on Windows, the paths
  themselves are compared: with their case on Linux, and without it elsewhere.
- The content of the script is not checked. The profile is not changed when the script is no longer declared: remove the line yourself.
- Without `pwsh` only the script is installed, and a note says so.

### Agent settings

Both kinds take a JSON source. A text in it can name variables, as in a `template`. The source decides what an agent may do, so review a
change of it like code; the command does not judge the values.

A source of `json-settings` has the objects `set` and `add`:

```json
{
  "set": {
    "sandbox": {
      "enabled": true,
      "excludedCommands": [],
      "network": { "allowedDomains": ["api.example.test", { "$host": ".config/example/agent-host" }] }
    }
  },
  "add": {
    "sandbox": {
      "filesystem": {
        "denyRead": ["~/.ssh"],
        "denyWrite": [{ "$repositories": { "below": "repos", "depth": 2, "entries": [".git/hooks", ".git/config"] } }]
      }
    }
  }
}
```

- `set` gives each member its value. An object is not replaced: its members are set in turn, and the others stay. A list is replaced as a
  whole, so an entry that is no longer declared goes.
- `add` puts the entries that a list lacks behind the installed ones. An entry that is no longer declared stays: remove it yourself.
- The command stops when the installed file has another kind of value where the source has an object, or a list in `add`.

After `apply`, this one file has the declared value for each member in `set`, and at least the declared entries in each list in `add`.
Nothing else in the file is judged or removed, and a member that stays can cancel a declared one. For the
[settings](https://code.claude.com/docs/en/settings-reference) and the [sandbox](https://code.claude.com/docs/en/sandbox-reference) of
Claude Code, declare these members in `set`, also with an empty list:

| Member | What an installed value can do |
| --- | --- |
| `sandbox.enabled` | `false`, also the default, runs every command outside the sandbox. |
| `sandbox.filesystem.allowWrite` | Commands can write to its paths. They can also read them, even in a `denyRead` directory (on Linux) or in a credential path that is hidden by default. |
| `sandbox.filesystem.allowRead` | It opens a path again that lies in a `denyRead` directory, and a credential path that is hidden by default. |
| `sandbox.filesystem.disabled` | `true` turns off the file limits, with every `denyRead`. |
| `sandbox.excludedCommands` | Its commands run outside the sandbox. |
| `sandbox.allowUnsandboxedCommands` | `true`, also the default, lets the agent ask to run a command outside the sandbox. |
| `sandbox.credentials.preset` | `none` shows the credential paths that are hidden by default. |
| `permissions.allow` | A rule can approve a command outside the sandbox without a question. `Edit(...)` adds a path that commands can write to, and `WebFetch(domain:...)` a host that they can reach. A `deny` rule wins over it. |

The project files `.claude/settings.json` and `.claude/settings.local.json`, the managed settings, and `--settings` are other sources, which
this kind does not see. Claude Code puts all of them above the user settings and joins their lists with yours.

A source of `codex-settings` is one object with the settings themselves, such as `approval_policy`:

```json
{
  "sandbox_mode": "workspace-write",
  "sandbox_workspace_write": {
    "network_access": false,
    "writable_roots": [{ "$repositories": { "below": "repos", "except": ["example-private"] } }]
  }
}
```

- An object becomes a table that replaces the installed one as a whole. Tables in tables are refused.
- The same settings are removed from every `[profiles.<name>]`, because Codex before 0.134.0 reads them there and lets them win. The source
  cannot have `profiles` itself.
- Settings stand at the start of the file and tables at its end. Settings that are right stay where they are. All other lines stay,
  with their comments, but a comment beside a replaced setting goes with it.
- The command finds where each setting starts and ends, and does not check the values of the others. It stops, and names the line, when it
  cannot tell that for certain, when `profiles` or a profile is an inline table, when a key has a character as an escape with its number,
  and when the file has a control character.

The kind covers this one file, such as `.codex/config.toml`, and only the declared settings in it. These can still decide something else:

- The file of a profile. Codex 0.134.0 and later [reads a profile](https://learn.chatgpt.com/docs/config-file/config-advanced) from
  `~/.codex/<name>.config.toml`, above the user configuration. Declare each such file as its own `codex-settings` entry.
- The `.codex/config.toml` of a trusted project, and `--config` or another option on the command line, which are above both.
- `default_permissions` and `[permissions.*]` in the same file, which stay as they are. Codex says
  [not to combine](https://learn.chatgpt.com/docs/config-file/config-reference) `default_permissions` with `sandbox_mode` or
  `[sandbox_workspace_write]`. Declare either `default_permissions` or these two, and remove the other from the file yourself. The tables of
  `[permissions.*]` have tables in them, so the source cannot have them.

An entry of a list in both kinds can be an object with only one of these members. Anywhere else these names are refused:

| Member | Entries that it stands for |
| --- | --- |
| `$repositories` | The Git repositories in `below`, a path below the home directory, as absolute paths. `depth` is the number of levels, from 1 to 5 (default: 1). `except` has names of directories to leave out with their content. `entries` has paths in each repository to return instead of the repository. With `existing`, a path that does not exist is left out. Hidden directories, links, and worktrees do not count. Without `entries`, a repository in another one is not found. |
| `$existing` | The path, when it exists, in the form of the host: on Windows with `\` between its parts. It must be absolute, such as `{{home}}/.ssh`; `~` is refused. |
| `$host` | The host that a file below the home directory names. With a `privateFiles` section it must be [a delivered file](#a-host-from-a-private-file) of that section. Without one, any file with the checks named here is accepted. An empty file stands for no host. A missing file [never removes an installed entry](#an-entry-that-would-be-lost). The file must be yours alone, and hold one exact DNS name. It needs the permissions `0600`, or on Windows an access list with only your account. No other account, except on Windows administrators and the system, may be able to change the directories on the way. |

#### A host from a private file

When the configuration has a `privateFiles` section, `$host` accepts only a file that is a `target` of that section, with the format `raw`, and that its
`receipt` lists as it is now. Otherwise the entry is left out with a note, or the command stops [when an installed entry would be lost](#an-entry-that-would-be-lost). The same holds for a delivered file that does not hold one exact DNS name. A file with other
permissions than the table names stops the command. `converge` writes the receipt; `private-files apply` writes it only with `--revision`.

- An edited or replaced file does not count until the next delivery. The comparison uses the inode and the times of the last write and the last
  change of the file that was read.
- On Windows the comparison uses only the time of the last write, which a program can set back, and nothing checks who owns the receipt or can write it.
- The receipt says nothing about the content, and not whether the encrypted file or the declaration changed since the delivery. Deliver again after such a change.
- A receipt that your group or others can write does not count. The next delivery replaces it.
- A program that runs as your account can write both the file and the receipt. The check finds stale and edited files, and does not stop such a program.

#### An entry that would be lost

While nothing decides the host of `$host`, one of the installed entries can be that host. So `home-files` stops, in a plan and an apply, when the installed list
would lose any entry then. One such file stops the whole command, so no other file or link is written. The message names the file, the list, the entries, and what decides the host. It shows at most five
entries that are texts, so a private host in the installed list appears in the output, and only counts the others. When the installed list loses nothing, as on a new computer, the entry is left out with a note.

- The host is not decided when the file is missing, or with a `privateFiles` section when it is not delivered as above or does not hold one exact DNS name.
- In `converge` a plan stops for such a list also when its apply would deliver the file first. When `private-files`
  fails, `home-files` still runs, and stops only when an installed list would lose an entry.
- To remove a host on purpose, deliver a value that is only a line break (`"\n"`), or without a `privateFiles` section make the file empty. Removing the entry of `$host` from the source also removes the host.
  A note names the file, the list, and the entries that a withdrawn host removes.
- In `codex-settings` a table on one line, or a list of them, that can have the list counts as one entry that is no text, and lists in the profiles of the file count too.

`$repositories` stops the command in these cases:

- An entry leads through a symbolic link, or `below` does.
- The path of a repository has a control character or one of `*`, `?`, `[`, `]`, `{`, and `}`, because the agent reads it as a pattern.
- Another account can change a directory that is searched, one between it and the home directory, or one that could be a repository, also
  when it is none. Its group may write to it only when the group holds no other account, as with a umask of 002 on Ubuntu.
  A name in `except` leaves a directory out. What is in a repository is not checked.
  On Windows the directories between the searched one and the home directory are not checked, and administrators and the system may change them.
- There are more than 500 repositories.

A repository that is created later needs another `apply`.

[`dotnet sandbox settings`](../SharedKernel.Sandbox.Tool/README.md#settings) can write the same file of Claude Code. Give each member one
owner: declare the `GIT_CONFIG_*` entries of `env` only there, with `gitConfiguration`, and everything in `sandbox` and `permissions` only
here. Its `settings` then have only `target`, `gitConfiguration`, and `"environment": false`. Its `deniedReadPaths` always go into
`sandbox.filesystem.denyRead`, so declare that list in `add` here: a list in `set` would remove them. Its `removeUndeclaredAccess` would
remove the entry of `$host`.

### Windows Terminal

`terminal-settings` keeps comments, trailing commas, the order, and every setting that the source does not have. The source is JSON that can
have comments too.

- An entry of `actions` is found by `id`, of `keybindings` by its keys in any order, of `newTabMenu` by `type`, and of `schemes` and `themes`
  by `name`. An entry that is found keeps its other members, and one that is missing is added.
- `profiles` can have `defaults` and `list`. A profile of the list is found by `guid`, or without one by `source` and `name`. A profile without a
  `guid` is changed but never added, because Windows Terminal generates it.
- When the source sets one side of `colorScheme`, a single scheme becomes the other side.
- Every other member is replaced as a whole, and comments inside the replaced value can be lost.
- The changed text is parsed again before it is written. The command stops when it does not hold exactly the merged settings.

No test runs Git for Windows, Windows Terminal, or a profile with redirected documents on a real Windows.

## Private files

`private-files` reads a decrypted JSON document from standard input and puts the declared values into files that only your account can
read. It does not decrypt anything, and it does not know where the document comes from. This command, and the others that read standard
input, exit with 2 when it does not end within two minutes:

```sh
decrypt-values | dotnet workstation private-files apply --revision "$(sha256sum values.enc.json | cut -d ' ' -f 1)"
```

```json
{
  "git": { "name": "Example", "email": "user@example.invalid" },
  "service": { "token": "<token>" },
  "app": { "key": "<key>" }
}
```

| Format | Content of the target |
| --- | --- |
| `raw` | The text of the value and nothing else, also no line end. |
| `git-identity` | A Git configuration with `name`, `email`, and the optional `signingKey` of an object. Without that member, `signingKeys` of the declaration decides. |
| `json-member` | The installed JSON object with the value as the member `name`. Several files can share the target. Other members stay; comments and the formatting do not. |

- A value is never an argument, a variable, part of a message, or in the receipt. The plan names only the targets.
- The files have the permissions `0600`, and missing directories get `0700`. On Windows only your account is in the access control list of a
  file, which is checked on the open file. A link, a file of another account, and a directory that others can write to stop the command.
- On Linux and macOS a home directory that is itself a link stops the command too: set `HOME` to the real directory.
- On macOS the command sets and checks the permissions, and not the access control lists that macOS has besides them. An entry of a directory
  that new files inherit can give another account access to a file in spite of `0600`. `ls -led` on the directory shows such entries.
- A target that changed after it was read is kept, and the command fails.
- `plan` and `apply` need the document. `status` does not: it exits with 0 when the last delivery had the same `--revision` and declaration
  and no file changed since. Use it to skip a decryption. On Windows it does not check the access control lists and says so on the
  error output; `plan` checks them.
- The configuration names the files that get the secrets, so all three commands apply [the rule for a trusted configuration](#usage), also
  on Windows.
- The receipt holds the revision, the SHA-256 of the declaration, the path of each signing key that the host chose and the document does not have, and for each target its
  inode, the time of its last write, and the time of its last change, which no program can set. It has no value, no digest of a value, and
  no length, so nobody can test a guess of a short secret with it.
- On Windows the receipt has only the time of the last write of each target. `status` there misses a change by a program that sets that
  time back; `plan` finds it.
- The revision is recorded as it is. Use the digest of the encrypted file, and never one of the decrypted text.
- A file that is no longer declared stays, and so does its value. Other programs of your account can read all of these files.

## Git credentials

`git-credentials` reads the same kind of decrypted JSON document from standard input and gives the declared values to Git as
credentials, so that a program that asks Git, such as `git` itself or `dotnet forge`, needs neither a variable nor a file with a token.
It does not decrypt anything, and it keeps nothing itself: the credential helper that your account has for the address does. Use a helper
that keeps credentials in the secure storage of the operating system, and declare it with an entry of `homeFiles.git.credentials`:

- On Windows and in WSL, [Git Credential Manager](https://github.com/git-ecosystem/git-credential-manager).
- In a Linux desktop session, the [keyring helper](#keyring-helper) of this tool. Debian and Ubuntu package no program of a keyring helper
  for Git: the `git` package has `git-credential-libsecret` only as source.

```sh
decrypt-values | dotnet workstation git-credentials apply --revision "$(sha256sum values.enc.json | cut -d ' ' -f 1)"
```

- A value is only on the standard input and output of Git, through [`git credential`](https://git-scm.com/docs/git-credential). It is
  never an argument, a variable, part of a message, or in the receipt. The plan names only the address and the user name.
- `plan` asks Git for the credential and compares it with the document. `apply` gives Git the credential, asks again, and fails when
  Git does not answer the same password, as with a helper that stores nothing.
- An address without a credential helper blocks the command, because Git would keep nothing.
- Git prompts no one: a missing credential is an answer. Git Credential Manager runs with interaction off.
- The value must be a text that is not empty and has no control character.
- `status` needs no document: it exits with 0 when the last delivery had the same `--revision` and declaration and Git still has a
  credential for each declared one. It cannot tell whether a kept password is still the delivered one; `plan` can. Use it to skip a
  decryption, and use the digest of the encrypted file as the revision, so that a rotated value is a new delivery.
- The configuration names the addresses that get the secrets, so all three commands apply [the rule for a trusted configuration](#usage).
- A credential that is no longer declared stays with the helper.

### Keyring helper

`git-keyring` is a [credential helper of Git](https://git-scm.com/docs/gitcredentials#_custom_helpers). It keeps credentials in the
Secret Service keyring of the desktop session, such as GNOME Keyring, by running `/usr/bin/secret-tool` of the package `libsecret-tools`.
Git names the operation as the one argument, and writes the description of the credential to standard input. The helper reads no
configuration and takes no `--root`.

A file of the kind `git-credential` names a program below the home directory, so start the helper from a script such as this one, and
install it with `executable`:

```sh
#!/bin/sh
exec workstation git-keyring "$@"
```

Git runs a helper in the directory of the repository, and a local tool is found only below the directory of its manifest. So `workstation`
stands for a command that starts the tool from every directory.

```json
"homeFiles": {
  "files": [
    { "source": "bin/git-keyring.sh", "target": ".local/bin/git-keyring", "kind": "managed", "executable": true },
    { "source": "git/forge-helper", "target": ".config/example/git-forge-helper", "kind": "git-credential" },
    { "source": "git/forge-reset", "target": ".config/example/git-forge-reset", "kind": "managed" }
  ],
  "git": {
    "recovery": ".example-recovery",
    "credentials": [
      { "address": "https://forge.example.invalid", "helper": ".config/example/git-forge-helper", "reset": ".config/example/git-forge-reset" }
    ]
  }
}
```

The source `git/forge-helper` sets the helper of that one address, and `git/forge-reset` clears the helpers of the system for it:

```ini
[credential "https://forge.example.invalid"]
    helper = !~/.local/bin/git-keyring
```

```ini
[credential "https://forge.example.invalid"]
    helper =
```

- `store` keeps the password of a protocol, a host, and a user, in place of the one that the keyring has for the same three. It does
  nothing without one of them or without a password.
- `get` answers the user name and the password. When Git names no user, it answers only when the keyring has exactly one user for the
  protocol and the host. With several users it answers nothing, because nothing tells which one is meant: put the user into the address of
  the remote, or set `credential.<address>.username`.
- `erase` removes the credential of the user, or of every user of the host when Git names none. When Git names a password, only a
  credential with that password is removed. Git tells every helper to erase a password that a server refused, also one that another
  helper answered.
- Any other operation does nothing and exits with 0, as Git requires.
- An item has the attributes `application` with the value `sharedkernel-workstation-git-keyring`, `protocol`, `host`, and `username`, and
  the label `Git: <protocol>://<user>@<host>`. The helper reads and removes only items with that `application`. `host` has the port when
  Git names one, and the path of a repository is not used.
- The password is only on the standard input and output of `secret-tool` and of the helper. It is never an argument, a variable, or part
  of a message.
- The helper asks no one and opens no terminal. The session can ask for the password of a locked keyring. `secret-tool` has 30 seconds
  for each run.
- When the keyring has no answer, the helper prints nothing and exits with 0, so Git asks its next helper: nothing is kept for the address, the
  keyring stays locked, `secret-tool` fails or does not answer in time, or its answer is not exactly one item.
- Without `DBUS_SESSION_BUS_ADDRESS` there is no desktop session, and every operation does nothing and exits with 0, also `store` and
  `erase`. A login through SSH or a sandbox without the session bus therefore gets no credential from the keyring and keeps none in it,
  and a credential that is erased there stays in the keyring.
- It exits with 2 and prints nothing on standard output when `/usr/bin/secret-tool` is missing, when `store` or `erase` fails, and
  when the description is larger than 64 KiB, has a line without `=`, or names a protocol, a host, a user name, or a password with a
  control character. A protocol, a host, or a user name that starts with `-` is refused too, and so is a password of more than 4096 bytes, which `secret-tool`
  would cut.
- Other programs of your account can read the keyring while it is unlocked, as with every Secret Service keyring.

### Token file helper

`git-token-file` is a credential helper of Git for a session that has no keyring, or that must not get the credential of the person, such as
a coding agent in a sandbox. It answers with the token of one file, for one user of one address. It reads no configuration and takes no
`--root`.

```ini
[credential "https://forge.example.invalid"]
    helper =
    helper = !workstation git-token-file --address https://forge.example.invalid --username example-agent --file ~/.config/example/forge-token
    username = example-agent
```

The empty `helper` clears every helper that Git read before it for the address. Without it, Git asks those too, and a session whose own token
is missing or refused gets the credential of the person. Give these settings to the session only, for example through `GIT_CONFIG_COUNT`, and
keep them after every other setting. As with the keyring helper, `workstation` stands for a command that starts the tool from every directory.

- It answers `get` only for `https`, for exactly the host and port of `--address`, and for the user of `--username` or when Git names no user.
  For any other question it prints nothing and exits with 0.
- `store`, `erase`, and any other operation do nothing and exit with 0. Git erases a credential that a server refused, and the file stays.
- `--file` must be an absolute path, because Git runs a helper in the directory of the repository. It must name a file and not a link, with mode 0600 or
  narrower, or on Windows closed to other accounts. The file holds one token of at most 4096 bytes; white space around it is ignored.
- A missing or refused file prints the reason on standard error, answers nothing, and exits with 2.
- The token is only on the standard output of the helper. It is never an argument, a variable, or part of a message.
- The file is readable for every program of your account. A sandbox decides which sessions can read it.

## SSH

`ssh-client` and `authorized-keys` read a JSON document from standard input, so its content is never an argument, a variable, or
part of a message. An unknown or repeated property is an error, and the limit is 1 MiB. Pipe the document from the program that
decrypts it, so that no plaintext file is left:

```sh
decrypt-hosts | dotnet workstation ssh-client apply
```

```json
{
  "version": 1,
  "hosts": [
    {
      "alias": "example",
      "hostName": "server.example.invalid",
      "user": "example",
      "port": 2222,
      "identityFile": "id_example",
      "ed25519HostKeys": ["<Base64 of the host's public key>"]
    }
  ]
}
```

A host needs only `alias` and `ed25519HostKeys`. `hostKeyAlias`, `serverAliveInterval`, and `serverAliveCountMax` are optional too. For
these hosts the client ignores the known-hosts files of the system and of the account, and offers only the named identity. A
`KnownHostsCommand` that you or the system configures can still name another key. The document is the complete list: a host that it leaves out
loses its block and its pins. `.ssh/config` keeps its content and gets the `Include` as its first line. Names cannot
hold an IPv6 address or a pattern. The declared `fragment` and `knownHosts` start with a header line, and an existing file without it,
unless it is empty, is not replaced.

```json
{
  "version": 1,
  "device": "example-desk",
  "authorizedKeys": ["ssh-ed25519 <Base64 of the public key> user@example.invalid"]
}
```

`authorized-keys` accepts 1 to 128 ed25519 keys without login options, and only a document whose `device` equals `--device`. It
behaves like this:

- The managed entries follow a line with the marker, the device, and their SHA-256. Every other line stays, so review those
  yourself: the plan prints the number of entries. There are two exceptions: a missing line end after the last line is added, and a
  line that equals a declared entry is dropped.
- Managed entries that were changed by hand, are marked for another device, or are there twice stop the command.
- The new file takes the place of the old one in one exchange, which a record in the recovery directory names first. The next `apply`
  finishes an interrupted one, and a change that another program made at the same moment is put back.
- Every replaced file stays in the recovery directory with the permissions `0600`. The directory grows without a limit and
  shows which keys had access earlier. Remove old files yourself, but no `pending.*` file before you
  compared it with `authorized_keys`.
- The file system must support an atomic exchange, as ext4, XFS, Btrfs, and tmpfs do.

`authorized-keys match` answers whether another list of public keys, such as the one of a cloud image or of an inventory, is the declared
one. It changes nothing. It reads the document that `documents.authorizedKeys` names, with the same checks of recipients, identity
file, and `device` as an apply of [`converge`](#documents), and reads a JSON object from standard input:

```sh
print-machine | dotnet workstation authorized-keys match --device example-desk --member sshKeys --identity /home/example/.config/age/work.txt
```

- `--member` is the name of a top-level member whose value is a text with one key or a list of such texts. It is a name and no path, so a
  `.` in it is a part of the name.
- The keys are compared as sets by their type and key material. The order, a repetition, and the comment do not count. A key of another type
  than ed25519 can be in the list and is always a difference.
- It exits with 0 when the sets are equal, with 1 when they differ, also for an empty list, and with 2 when it cannot compare them. A command
  line that does not parse and a canceled run exit with 1 too, so only 1 together with the line `the keys on standard input differ from
  the declared keys` on standard output is the result of a comparison.
- An entry with login options, such as `from=` or `command=`, is refused with 2, because the options change what the key may do. So is an entry
  that is no well-formed key on one line, without a space or a line end around it.
- It also exits with 2 without the member, for text that is no JSON object, for a property that any object repeats, for more than 1 MiB, and for
  a terminal, which it refuses before it decrypts. No message shows a key or anything else of the input. The bytes of the input are
  overwritten after use. After a timeout or a cancellation one more part of the input can arrive: it is overwritten as soon as its read
  returns, but not when the process ends before that. The texts of the compared keys stay in memory until the process ends.
- `--identity` is needed when `documents.authorizedKeys` names an encrypted file. A [vault item](#vault-items) needs none.
- `--secrets-root` names the root of the encrypted files and of `.config/sharedkernel-secrets.json`, as for `converge`. Without it that is the root
  of the repository. The configuration of this tool always comes from `--root`. In an elevated process it refuses to read the document.

`ssh-listener` installs the server settings and two systemd drop-ins, and then lets the socket `ssh.socket` listen. It needs the
OpenSSH packages of Debian or Ubuntu, and it does not install them or open a firewall. Without an installed server it installs
only the files.

- Before a file is installed, `sshd -t` checks the new settings followed by the present `/etc/ssh/sshd_config`. This proves that sshd
  accepts them together with the host keys and the other settings of the host. It does not prove that they win over
  a drop-in with an earlier name, that the port is free, or that you can log in. After the installation `sshd -t` checks the
  settings as the server reads them, and only then the socket restarts.
- When a part fails, the previous files come back, the units that ran before start again, and the message says whether that worked.
  After Ctrl+C the running command ends first, and then the previous state comes back.
- Each command of root has 2 minutes, which include the time for the password of `sudo`. The previous state comes back also after a
  command that took longer, but that command may still be running then and change the host afterwards. The message says so: check the
  SSH server before you close the session. The restore as a whole has about 2 minutes. After Ctrl+C, wait up to 6 minutes for the end.
- A run that dies between the stop and the start of the units, for example with a dropped session, restores nothing and leaves no
  listener. The next `plan` reports it. Run `apply` from a local console, or in a session that survives a lost connection, such as
  one of `tmux`.
- `/var/lib/sharedkernel-workstation/ssh-listener.accepted` belongs to root and holds the digest of the files that `sshd -t` accepted and
  the socket last started with. While it is missing or differs, `plan` reports a change.
- Root installs the `hardening` file, so this file and each directory from the root down to it must belong to your account or root,
  must not be links, and must not be writable by the group or others. The directories above the root have the rule of the
  [configuration](#usage). The limit is 64 KiB. The plan prints the SHA-256 of each file that it installs.
- The present directories from `/etc` down to each installed file must belong to root, must not be links, and must not be writable by the
  group or others.
- A file of the same name that another program wrote is kept beside the new one as `*.before-workstation`, which only root can read. When that name is taken too, the command stops.
- A present file must belong to root and its group. The command stops at any other one, because a restore would lose that owner or group.
  A restore also does not bring access control lists and extended attributes back.
- The files wait in `XDG_RUNTIME_DIR` until root copies them. The command stops when it is unset or not a directory of your account
  with the permissions `0700`.
- Without a key in `.ssh/authorized_keys` the server is turned off. The command knows no other way to log in. When
  `.ssh/authorized_keys2` has content, or the server settings name another `AuthorizedKeysFile`, an `AuthorizedKeysCommand`, `TrustedUserCAKeys`,
  or an `Include` from elsewhere, it changes nothing and stops. It also stops when your account cannot read one of the settings files,
  because another login cannot be ruled out then. Add a key to `.ssh/authorized_keys` first in these cases. The command does not look for
  passwords or other methods.
- systemd checks once, when a unit starts, that `authorized_keys` has content. The units wait for the mount of the home directory. A
  home directory that is unlocked or mounted by hand after the start keeps the socket off until you start it.
  A home directory on a network mount is not supported, because the socket starts before the network does.

The files of the home directory are checked without following links. On Linux the directories also stay open during the
change, and one lock on the home directory keeps two of these commands apart. No part of the path of the home directory may be a
link there. On macOS and Windows a program of the same account could exchange a directory between the check and the use.

## Container engine

`engine` lets a host use the engine of another account of the same host, which [`engine local`](#engine-local) checks. It also lets a host use the rootless Podman of another host, or Windows the one of a WSL distribution. The API of the engine stays at its
private socket, and the client reaches it through SSH, as the
[documentation of Podman](https://docs.podman.io/en/latest/markdown/podman-system-service.1.html) recommends. Run `engine server` at the
engine and `engine client` at each client.

`engine server` enables and starts `podman.socket` of the user manager, the unit that Podman ships, and stops and disables the units of
`forbiddenUnits`:

- It installs no unit, opens no TCP port, and handles no key. It does not remove the file of a forbidden unit.
- When a socket, a timer, or a path that `forbiddenUnits` does not name can start a forbidden unit, the command stops before a change and
  names it. Add that unit too.
- A `podman.socket` that listens anywhere else than at `podman/podman.sock` in `XDG_RUNTIME_DIR`, and a run as root stop the command before a change.
- The user manager runs only while your account has a session, unless you enable lingering with `loginctl enable-linger`. The command does
  not do that.
- The host also needs an SSH server, such as the one of `ssh-listener`, and the public key of the client, which `authorized-keys` can add.
- Whoever can log in to the account controls its containers, and through them the files of the account. Restrict the key in
  `authorized_keys` when it is only for the engine.

`engine client` keeps one connection in the list that `podman system connection list` prints:

- A connection of the same name with another address or another identity file is removed and added again. The plan shows both addresses, without a password that the
  existing one has. When the connection was the default, the new one is it again. When a run ends between the two commands, the
  connection is missing, and the next `apply` adds it.
- A connection of a Podman machine, or one from a file that Podman does not write, stops the command. Every other connection stays.
- Without `makeDefault` the present default stays. Podman itself makes the first connection of an account the default.
- The identity file is only named. The command does not check that it exists, and never reads, creates, or prints it. `~/` is your
  home directory. Podman asks for the passphrase of an encrypted key, and also offers the keys of a running SSH agent.
- `podman` comes from the absolute directories of `PATH`, on Linux too, so the command refuses to run with administrator rights: use an ordinary terminal. `CONTAINER_HOST` and
  `CONTAINER_CONNECTION` are ignored for the command, but they still win over the default connection when you run Podman yourself.
- The connection is for Podman and for programs that start `podman`. Programs that speak the Docker API themselves, such as the Docker CLI and
  Testcontainers, cannot use it. On Windows [`engine pipe`](#engine-pipe) is for them.
- The command does not connect to the engine. Test the result with `podman --connection example info`.

Pin the key of the SSH server before the first connection. Podman reaches a connection with its own SSH client, which
reads the keys only from `~/.ssh/known_hosts`, so the pins of `ssh-client` do not apply to it. The `ssh_config` of `containers.conf` and
`podman --ssh native` do not change that client. It
[accepts and records the key of an unknown server](https://github.com/podman-container-tools/container-libs/blob/main/common/pkg/ssh/connection_golang.go)
without a question, and refuses a server whose key changed. Let `home-files` add the key with a file of the kind `line` and the target
`.ssh/known_hosts`, whose source is this line:

```text
[server.example.invalid]:2222 ssh-ed25519 <Base64 of the host's public key>
```

For a WSL distribution of the same Windows host, `engine pipe` adds this pin and creates the key, so nothing else is needed.

With the port 22 the name stands without brackets and port.

`plan` and `apply` of `engine client` read that file first and exit with 2, before Podman starts, until it pins a key of the declared
host and port. They never add one:

- A plain or a hashed host name counts, in the same case as `host`. A pattern with `*` or `?`, a line that excludes a host with `!`, and a
  `@cert-authority` line do not count.
- An IPv6 address with the port 22 counts only as plain text without brackets, because versions of Podman differ in how they hash it, and
  none reads a line that has it in brackets without a port.
- A `@revoked` line that names the host, with or without brackets, or that has a pinned key of it, stops the command.
- The file must be a regular file of your account, and only its owner may write to it and to `.ssh`. On Windows the command checks neither
  the owner nor the access list of the file.

Podman [also reads](https://github.com/containers/podman/blob/v5.7.0/pkg/bindings/connection.go) `~/.ssh/config` and
`/etc/ssh/ssh_config`, and a `HostName` there replaces `host` before Podman looks the key up. So both commands also exit with 2, before
Podman starts, when one of these files could do that:

- A `HostName` other than `host` counts when it stands before the first `Host`, in a `Host` block with a pattern that can match `host`, such
  as `*`, or in any `Match` block. Declare the real name as `host`, or exclude it from the block with `!` and the exact name.
- `Include` is followed, also with `*` and `?` in the name of the file. One that counts for `host` stops the command when it starts with `~`,
  which Podman does not expand, or has quotes, `%`, `$`, `[`, `..`, or a pattern in a directory. Write the absolute path instead.
- A line that Podman could read in another way stops the command too: a key outside ASCII, a tab or another special character between the
  words of `Host` and `Include`, and a carriage return that does not end a line.
- The files are read only when `plan` or `apply` runs, and nothing checks them when Podman connects later. The command does not check their
  owner or permissions.
- `User`, `Port`, and `IdentityFile` do not matter, because the connection has all three.
- Podman takes the home directory from the account, and the command from `HOME`. Do not run it with another `HOME`.

### Engine pipe

`engine pipe` offers the engine of a WSL distribution at a named pipe of your Windows account, for programs that speak the Docker API. One `apply`
does everything on a new host, and a further one finds nothing to change. **`plan`, also the one of `converge`, starts the distribution when it is stopped**,
because it reads files there, and its question to the engine can start `podman.service`. `apply` does these things:

1. It creates the `identityFile` of `engine.client` with `ssh-keygen.exe` of Windows: an ed25519 key without a passphrase, which only your account,
   administrators, and the system can read. A present key is never replaced. One with a passphrase, of another type, or with wider access stops the command.
2. It adds the ECDSA key of the SSH server to `~/.ssh/known_hosts`. The key comes from `/etc/ssh/ssh_host_ecdsa_key.pub` in the distribution, not from the
   network.
3. It adds the public key to `~/.ssh/authorized_keys` of `user` in the distribution, for forwarding only.
4. It starts `win-sshproxy.exe`, the program that Podman itself uses for its machines, and waits up to 75 seconds until the engine answers `GET /_ping` at
   the pipe. When another account can change the program or its directory, or when `USERPROFILE` names another home directory, it starts nothing.
5. It registers that program for your next sign-in, in `HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run`.
6. It removes your variable `DOCKER_HOST` when `retiredDockerHosts` has its value, and sets `TESTCONTAINERS_DOCKER_SOCKET_OVERRIDE` to `socketPath` and
   `TESTCONTAINERS_RYUK_CONTAINER_PRIVILEGED` to `true`. Another value of these variables stops the command
   before a change, and so does a `DOCKER_HOST` of the whole host, unless `name` is not the default and the value names the declared pipe. So does any value of `DOCKER_CONTEXT`, `DOCKER_TLS`, or `DOCKER_TLS_VERIFY`. Open terminals keep their old variables.

> **The key gives full control of the engine, and so of the files of the account in the distribution.** A program that reads the key or opens the pipe
> can start a container that mounts them. Every program of your Windows account can do both.

What the key and the pipe allow:

- The line in `authorized_keys` permits no terminal and no command, opens no TCP port in the distribution, and works only for connections from the loopback
  address there. It can reach every TCP address and every Unix socket that the account in the distribution can reach, and create a socket there, because the
  [manual of sshd](https://man.openbsd.org/sshd.8) describes no option that names one socket.
- `authorized-keys` and `engine pipe` can share the file. Each one keeps the lines of the other. A further line with the same key stops the command,
  because it could allow more.
- A line that another program, such as `ssh-copy-id`, adds to `authorized_keys` in the moment between the last comparison and the replacement is lost.
- Only your account, administrators, and the system can open the pipe.

With another `name` than `docker_engine`, clients need `DOCKER_HOST`, and no spelling works for all of them. The command sets
`npipe://./pipe/<name>`, because Testcontainers for .NET 4.17.0
[refuses the other one](https://github.com/testcontainers/Docker.DotNet/blob/v4.3.3/src/Docker.DotNet.NPipe/DockerHandlerFactory.cs). The Docker CLI needs
`npipe:////./pipe/<name>`: give it that with `--host`. A variable that already has one of the two spellings for the declared pipe stays, unless
`retiredDockerHosts` lists it. After a change of `name`, list the value that the command set for the former name in `retiredDockerHosts`, or remove the variable.

With the default name neither client needs a variable, and a `DOCKER_HOST` that `retiredDockerHosts` does not list stops the command, also when it names the
pipe. `docker context use` stores its choice in `~/.docker/config.json`, which also wins over the default pipe, and the command does not notice it.

.NET Aspire can start containers through the pipe with the Docker CLI: set `ASPIRE_CONTAINER_RUNTIME` to `docker`. Its Podman runtime does not work here with
Aspire 17.0.1: it copies files into a container through a Podman machine, and the engine of a WSL distribution is none.

What the helper needs:

- **It accepts every server when `~/.ssh/known_hosts` has no line for it**
  ([source](https://github.com/containers/gvisor-tap-vsock/blob/main/pkg/sshclient/bastion.go)). `apply` checks the line right before it starts the helper.
  At sign-in Windows starts the helper without that check, so do not remove the line. `plan` reports a missing one, and `apply` then restarts the helper.
- It uses only the first line that names the server in plain text. When that line has another key, the command stops and changes nothing. After you
  create new host keys in the distribution, remove the old line.
- At sign-in it tries 60 times to reach the SSH server and then ends. That takes about a minute when the server refuses at once, and several minutes when
  each try waits. The distribution must run by then. Otherwise run `engine pipe apply` again.
- Windows allows 260 characters for the command at sign-in. The command stops when the paths are longer.
- A pipe that another program serves, such as Docker Desktop or a Podman machine, stops the command, and that program goes on. Only a
  `win-sshproxy.exe` with the state directory `%LOCALAPPDATA%\engine-pipe` and the declared pipe is restarted, also one of a former directory of Podman.
  After a change of `name`, the helper of the former name runs until you sign out.
- Another local account can create the pipe before the helper does at sign-in, and Docker clients then talk to its program: `apply` detects that, the sign-in
  does not.
- When you disable the entry in the startup list of Task Manager, the value in `Run` can stay, and `plan` then still reports success.

To undo everything, remove `engine.pipe` from the configuration, and then do this by hand:

1. In the distribution, remove the line that ends with `sharedkernel-engine-pipe` from `~/.ssh/authorized_keys`. From then on the key opens no new connection.
2. End the `win-sshproxy.exe` whose command line has `%LOCALAPPDATA%\engine-pipe`. A Podman machine has others.
3. Remove the value `SharedKernel engine pipe` from `HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run`.
4. Remove your variables `TESTCONTAINERS_DOCKER_SOCKET_OVERRIDE` and `TESTCONTAINERS_RYUK_CONTAINER_PRIVILEGED`, and `DOCKER_HOST` when it names the pipe.
5. Delete the directory `%LOCALAPPDATA%\engine-pipe`.
6. When `engine client` does not use them either, remove the key files of `identityFile` and the line of the server in `~/.ssh/known_hosts` on Windows.

In `converge` the section `engine-pipe` runs before `engine-client`, which needs its key and its pin. Before the first apply, a plan therefore reports that
`engine-client` misses the pin, and exits with 2.

### Engine local

`engine local` is for a host where a service account owns the engine and offers its Docker API to a group at a Unix socket, for example through a relay of
launchd on macOS. It checks these things in this order, and stops at the first one that differs:

1. The socket is a socket and no link, and has exactly the declared owner, group, and permissions.
2. The engine answers the Docker CLI at that socket.
3. The Docker CLI uses the declared Compose plugin, and that has at least the declared version.

`plan` and `apply` do the same, because the command changes nothing. It exits with 0 or 2, and the message names what differs. The account that owns the
engine corrects the socket. The command ignores the present context and the `DOCKER_` variables, which still count when you run `docker` yourself.

> **Every member of the group controls the engine, and so the files of the account that runs it.**

Let `homeFiles` link the plugin of a package manager. In `converge`, `engine-local` runs after `home-files` and the packages. Before the first apply, a plan
only lists the missing link, so it reports that the Docker CLI has no such plugin, and exits with 2:

```json
"homeFiles": {
  "files": [],
  "linkDirectory": ".docker/cli-plugins",
  "links": [{ "name": "docker-compose", "target": "/opt/example/bin/docker-compose", "mayBeMissing": true }]
}
```

The tests of the `engine` commands use fake versions of `systemctl`, `podman`, `docker`, `stat`, `wsl.exe`, and `ssh-keygen.exe`. The script for `authorized_keys` runs in a real shell. No test runs a
real Podman, `win-sshproxy.exe`, or an SSH connection between the two ends.

## WSL

`wsl conf` changes only the declared keys and keeps comments, order, and line endings. The first change keeps the present file as
`/etc/wsl.conf.before-workstation`. A section or a key that is there twice stops the command. WSL reads the file when the
distribution starts, so restart the distribution yourself after a change. The command does not know which keys WSL supports, and it does not change `.wslconfig` of Windows.

WSL runs `boot.command` as root at every start of the distribution. `wsl conf` refuses it, and every key of `boot` other than `systemd`,
`protectBinfmt`, and `initTimeout`, unless the section also has `"allowBootCommand": true`. The plan shows the whole command.

With root as `user.default`, every program that Windows starts in the distribution without another user runs as root. `wsl conf` refuses
that value, also as `0`, unless the section has `"allowRootUser": true`. The keys of the other sections pass without a permission:

- `interop.enabled` lets Linux programs start Windows programs with the rights of your Windows account, and `interop.appendWindowsPath` adds
  the Windows `PATH`.
- `automount.enabled` mounts the Windows drives, `automount.root` names their directory, `automount.options` sets their owner and
  permissions, and `automount.mountFsTab` mounts what `/etc/fstab` names.

`wsl journal` writes `/etc/systemd/journald.conf.d/90-sharedkernel-workstation.conf` and restarts `systemd-journald.service`. When the limits are already in effect
through other files, it changes nothing. When a file that systemd reads later sets another value, or the restart fails, the previous state comes
back.

Both commands have the rules of `ssh-listener` for a present file, which must belong to root and its group, and for the directories from
`/etc` down to it.

`wsl health` prints every condition that is not met, and one that it cannot observe counts as not met. It never starts `sudo`. With `--notify` it
reads a JSON document from standard input, also when there is no problem, so a missing or malformed secret is found early:

```sh
decrypt-notification | dotnet workstation wsl health --notify
```

```json
{
  "address": "https://notify.example.invalid/<topic>",
  "token": "<token>"
}
```

- The document has either `token`, which is sent as a bearer token, or `password`, which is sent with the user by basic authentication.
- `user` and `address` take the place of `notifyUser` and `notifyAddress`, and are needed when the settings leave them out. An address has the
  rules of `notifyAddress` in both places. With a token neither place may name a user.
- Leave `notifyAddress` out of the settings when whoever knows the address can read or send there. On an open server of
  [ntfy](https://docs.ntfy.sh/publish/) the topic is in effect a password. With access rules on the server the address can stand in the settings.
- The limit is 1 MiB, and a secret has 1 to 1024 visible ASCII characters without spaces.

The secret and the address are never an argument, a variable, or part of a message. The problems are sent as text within 15 seconds, without following a
redirect. A notification that fails is printed to the error output, and the exit code stays 1. The certificate of the server is also checked for a
revocation, so an address whose authority offers no such information fails. A host name is not resolved for a check, so it can
still lead to a private address. No test sends to a real server, and no test runs a real
`systemd-analyze` or `systemctl`.

## The order of localhost on Windows

On Windows `localhost` means `::1` first and `127.0.0.1` second. With the
[mirrored networking](https://learn.microsoft.com/windows/wsl/networking#mirrored-mode-networking) of WSL, a connection from Windows to `::1` does
not reach a port that a distribution holds. It gets no refusal either, so a program waits until its own time limit before it tries `127.0.0.1`, or
fails. `loopback-order` is for such hosts, and does nothing without the section `loopbackOrder`.

It adds one row to the prefix policies, the table by which Windows orders the addresses of a name: `::ffff:127.0.0.0/104` with the precedence 60 and
the label 4. That prefix covers only the addresses of the host itself that start with `127.`. IPv6 stays on, and all other addresses keep their
order. A program that listens only on `::1` is still found, after `127.0.0.1` refused the connection.

**When Windows has one stored row, it starts with the stored rows alone**, and a new Windows has none. So `apply` works in this order:

1. It stores every row in use that is not stored yet, unchanged, also one that you changed or added. A stored row keeps its own values.
   The row for `::1/128` comes last, and a cancellation waits until all rows are stored.
2. It adds its row to the table in use. New connections use it at once.
3. It stores its row, when all others are stored.

**When an apply fails or is interrupted in the first step, only some rows are stored: do not restart Windows, and run `apply` again.** After a restart in
that state the other rows are gone, and the command stops until you [restore them](#restore-the-prefix-policies-of-windows).

The command stops before a change when the table in use lacks one of the nine prefixes of a new Windows 11, because it would store a damaged table,
and when `::1/128` has a precedence of 60 or more. A later `plan` reports when the row of the command is missing or different in one of the two tables, and
when a row in use is not stored. It does not report another row whose stored values differ from the values in use. The stored table can also keep
a later change of the defaults of Windows, or the Windows setting that prefers IPv4 to IPv6, from having an effect.

Only a restart proves that the rows are stored correctly. Restart Windows after the first `apply`. Then `loopback-order plan` must find nothing to
change, and `netsh interface ipv6 show prefixpolicies` must still list the other rows.

To undo it, remove `loopbackOrder` from the configuration, and run these commands in an elevated terminal:

```powershell
netsh interface ipv6 delete prefixpolicy ::ffff:127.0.0.0/104 store=persistent
netsh interface ipv6 show prefixpolicies
```

On Windows 11 the first command removes the row from both tables. The other rows stay stored with the values that they had.
`netsh interface ipv6 reset` removes them too, but it also removes every other IPv6 setting of the host.

The tests use a fake `netsh`. One test reads the tables of a real Windows, and no test writes to one. A trial by hand in a Windows
Sandbox of Windows 11 stored the table, and all ten rows were in use after a restart. After six rows were deleted, the command stopped as described.

### Restore the prefix policies of Windows

A new Windows 11 has these rows:

| Prefix | Precedence | Label |
| --- | --- | --- |
| `::1/128` | 50 | 0 |
| `::/0` | 40 | 1 |
| `::ffff:0:0/96` | 35 | 4 |
| `2002::/16` | 30 | 2 |
| `2001::/32` | 5 | 5 |
| `fc00::/7` | 3 | 13 |
| `3ffe::/16` | 1 | 12 |
| `fec0::/10` | 1 | 11 |
| `::/96` | 1 | 3 |

`netsh interface ipv6 show prefixpolicies` lists the rows in use. In an elevated terminal, run these two commands for each row that is missing there, with
its own values, and also for a missing row that you added yourself. The first command restores the row in use, and the second one stores it:

```powershell
netsh interface ipv6 add prefixpolicy ::1/128 50 0 store=active
netsh interface ipv6 set prefixpolicy ::1/128 50 0 store=persistent
```

Do not restart Windows before `netsh interface ipv6 show prefixpolicies store=persistent` lists all rows too. Then run `loopback-order apply` again. Microsoft documents
[the commands](https://learn.microsoft.com/windows-server/administration/windows-commands/netsh-interface). They restored a table with only three default
rows in a Windows Sandbox of Windows 11, also after a restart.

## The dynamic TCP ports of Windows

Windows gives the ports of its dynamic range to outgoing connections, and WinNAT reserves blocks of them at each start. A program cannot listen on a
port in a reserved block: it gets "address already in use" or "access denied", although no program holds the port. This also hits a server in
a WSL distribution with mirrored networking. The blocks move with each start, so the failure comes and goes.

By [default](https://learn.microsoft.com/troubleshoot/windows-server/networking/default-dynamic-port-range-tcpip-chang) the range has 16384 ports from 49152,
above the ports that servers commonly use. The registry value `MaxUserPort` of old Windows versions, or a program, can have moved it down.
`dynamic-ports` sets the range that `dynamicPorts` declares, for IPv4 and IPv6, in use and for the next start. `start` is at least 1025 and `count` at least 255. Find
out why a host has another range before the first `apply`, because a program can depend on it. The plan names the present range.

- The change applies to new connections at once. A block that is already reserved stays until WinNAT starts again, at the latest with the next start of Windows.
- The command does not read or remove `MaxUserPort`. When a later plan reports the old range again, something on the host sets it.
- To undo it, remove the section, and run `netsh interface ipv4 set dynamicportrange protocol=tcp startport=<start> numberofports=<count>` with the values that the plan
  named, in an elevated terminal, and the same for `ipv6`. Windows accepts no start below 1025, so take 1025 and correspondingly fewer ports for a lower one.

## Tailscale without a signed-in user

On Windows Tailscale disconnects while nobody is signed in, so the host cannot be reached after a restart. With `"tailscale": { "unattended": true }` the command turns on its
[unattended mode](https://tailscale.com/docs/how-to/run-unattended). It changes no other preference and does not sign in to a tailnet. It uses only
`Tailscale\tailscale.exe` below the directory for programs, and stops when that is missing. It needs Tailscale 1.102.1 or later, which has `tailscale get`. The change needs no elevated terminal.

Everyone whom the rules of the tailnet allow can then reach the host whenever it runs. To undo it, remove the section and run `tailscale set --unattended=false`.

## The sign-in to Tailscale

`tailscale sign-in apply` signs a new host in to its tailnet and waits until you have completed the sign-in in a browser. It prints the address, and on Windows it also
opens it. A plan only reports whether the host is signed in. The command reads no configuration, so `--root` has no effect, and `converge` does not run it.

It runs `tailscale up` with the coordination server that Tailscale already uses, for example from a policy, and keeps the unattended mode of Windows. Tailscale refuses
the sign-in when another preference differs from its default: run `tailscale up` with that preference yourself then. On Linux the sign-in runs as root, so `apply` needs
`--allow-elevation`. On Windows an elevated terminal is refused, because the browser would get its rights.

## Fonts of the account on Windows

Windows offers a font below your home directory to programs only when it is registered. `fonts` registers each declared file below
`HKEY_CURRENT_USER\Software\Microsoft\Windows NT\CurrentVersion\Fonts` under the name of the file, and tells the running programs. It needs no elevated terminal.
It downloads nothing: declare the file in `.config/sharedkernel-externals.json`, for example, which `converge` installs before. A plan does not check that the file
exists. An entry of a font that is no longer declared stays, so remove it by hand.

## A WSL distribution that starts with Windows

Windows starts a WSL distribution only when a program of its account needs it, so its services do not run after a restart until you sign in. `wsl-boot` registers a
scheduled task that starts the distribution of `--distribution` together with Windows. The task runs as your account without administrator rights and stores no
password. Only administrators can change it. It starts `/bin/true` in the distribution and ends: the distribution keeps running only while systemd or another
service holds it. The task repeats every minute for the first five minutes, because WSL can fail right after Windows starts.

A task of the same name that starts the distribution with other settings is replaced, and the plan names each difference. A task that starts another program is
refused. A changed name leaves the task of the earlier name, so remove that one by hand.

## System files

`system-files` copies files of the repository below `/etc`, owned by root with the permissions `0644`. Do not put a secret there. For a source
the rules of the `hardening` file of `ssh-listener` apply: only your account or root may be able to change it.

- A target is `/etc/dconf/db/<name>.d/<file>`, `/etc/dconf/db/<name>.d/locks/<file>`, or `/etc/dconf/profile/<name>`. Any other one must
  also stand in `otherTargets`, as in `"otherTargets": ["/etc/example/policy.json"]`. Each name there is the exact path of one declared
  file, never a directory or a pattern. Other programs also read files below `/etc` that make them run something as root, so review
  each such target before you name it.
- These targets are refused also when `otherTargets` names them, because they can give root access or belong to another command: names directly below `/etc` that start with
  `sudo`, `passwd`, `shadow`, `group`, `gshadow`, `pam.`, `cron`, `ld.so.`, `profile`, or `environment`, everything below them, and
  `anacrontab`, `init.d`, `modprobe.d`, `polkit-1`, `rc.local`, `ssh`, `systemd`, `udev`, `ufw`, `default/ufw`, and `wsl.conf`. A path with `..`, `.`, or `//` is refused too.
- The present directories from `/etc` down to a target must belong to root, must not be links, and must not be writable by the group or others.
- A present file must belong to root and its group. The command stops at any other one, because a restore would lose that owner or group.
  A restore also does not bring access control lists and extended attributes back.
- A present file that this command did not write is kept beside the new one as `*.before-workstation`, which only root can read. When that name is taken too, the
  command stops. A program that reads every file of a directory would also read the kept one.
- When a part fails or you press Ctrl+C, the files that were there before come back.
- `/var/lib/sharedkernel-workstation/system-files.accepted` belongs to root and records the digests of what was installed.
- A file that is no longer declared stays. Files with another owner or other permissions are not supported.
- Your account must be able to read the targets. No test installs a file as root.

## Desktop and account

`dconf` writes only the declared keys that differ, and leaves every other key. It refuses to run as root.

- A value is checked as GVariant text before anything runs, and is one argument of `dconf`, so no shell reads it. `dconf` checks its type.
- The value is compared as text with what `dconf read` prints. When dconf prints it in another form after a write, `apply` fails and shows that form. Declare that one.
- Plans show the present and the declared value. Do not put a secret there.
- Some keys start programs in your session, such as custom keyboard shortcuts. Review them like a script.
- A key that is no longer declared stays, and a key that no program reads is not noticed.

`account` changes the account that runs the command, as the databases of the host name it. It never removes a group.

- The shell must be in `/etc/shells`, and every account must be able to run it. `nologin` and `false` are refused.
- A group must exist. A name that is only digits is refused, and so is another name for the group with the number 0.
- A shell, a group, and an account name that start with `-` are refused, so `usermod` never reads one as an option.
- A change takes effect at the next login. When a later change fails, an earlier one stays.

Every declared group must also stand in `acknowledgedGroups`, except for these two. The comparison is exact, so `Render` is not `render`.

| Group | Why it is harmless |
| --- | --- |
| `render` | It opens the render nodes of the graphics processor, which compute but do not show or read a screen. |
| `kvm` | It opens `/dev/kvm`, which runs a guest with the rights of the account. |

They are harmless only as distributions set them up. A plan warns about each other group before it adds the account. It knows what a member of these can do:

| Group | What a member can do |
| --- | --- |
| `root` | Use what the group of root may read or write, which includes many files of the system. |
| `sudo`, `wheel`, `admin` | Run every program as root. |
| `docker`, `lxd`, `incus`, `incus-admin`, `microk8s` | Start containers through a service of root, and in most setups mount the whole file system as root. |
| `libvirt` | Give a guest every disk and file of the host. |
| `disk` | Read and write the raw disks below every file permission. |
| `kmem` | Read the memory of the kernel. |
| `shadow` | Read the password hashes. |
| `adm`, `systemd-journal` | Read the logs of the system, which can hold secrets. |
| `staff` | Replace programs below `/usr/local`, which root also runs. |
| `input` | Read every key that is pressed, also a password. |

For every other group the plan says that its rights are not known. The rules of sudo and polkit can give each group more rights, also a harmless one, so
review them.

## Systemd drop-in files

`systemd-dropins` installs `/etc/systemd/system/<unit>.d/<name>` and runs `systemctl daemon-reload`. It never starts, stops, or restarts a
unit. The resource limits of a slice or a service, such as `MemoryMax`, `TasksMax`, and `CPUQuota`, may still act on a running unit as soon as
systemd reloads, so be ready for that. Other values usually take effect at its next start.

- A unit that can lock you out or switch a protection off must also stand in `acknowledgedUnits`: every slice, every unit whose name starts with `systemd-`,
  `ssh`, `sshd`, `user@`, `user-runtime-dir@`, `getty@`, `serial-getty@`, `console-getty`, `container-getty@`, `sssd`, `dbus`, `dbus-broker`, `polkit`,
  `NetworkManager`, `gdm`, `gdm3`, `sddm`, `lightdm`, `ufw`, `firewalld`, `nftables`, `iptables`, `ip6tables`, `netfilter-persistent`, `auditd`, `apparmor`, and `fail2ban`. The list cannot be complete, so review the limits of each unit that your access needs.
- Another name of a unit is refused with the name that systemd uses. Declare that one.
- The unit must be loaded. Its name is one mount, service, slice, or timer. A name that ends with `-` or `@` before the kind is refused,
  because its directory applies to more than one unit, and so is a name with a backslash.
- Only the keys of the next table are accepted. None of them names a program, an account, a path, an environment, or another unit.
- A present file that this command did not write stops it. One that it wrote is replaced.
- When a part fails or systemd can no longer load a unit, the previous files come back. systemd only logs a value that it does not
  understand, so read its log after the first `apply`.
- The least values below only refuse obvious mistakes. A larger limit can still keep a unit from working. A file that is no longer declared stays.

| Section | Keys |
| --- | --- |
| `Unit` | `StartLimitBurst`, `StartLimitIntervalSec` |
| `Mount` | `Options`, `TimeoutSec` |
| `Service` | `LimitNOFILE`, `RestartSec`, `TimeoutStartSec`, `TimeoutStopSec`, and the keys of `Slice` |
| `Slice` | `CPUQuota`, `CPUWeight`, `IOWeight`, `MemoryHigh`, `MemoryMax`, `MemorySwapMax`, `TasksMax` |
| `Timer` | `AccuracySec`, `Persistent`, `RandomizedDelaySec` |

| Key | Accepted values |
| --- | --- |
| `CPUWeight`, `IOWeight` | 1 to 10000 |
| `CPUQuota` | At least `5%`; more than `100%` is more than one processor |
| `MemoryHigh`, `MemoryMax` | At least `16M` in bytes or with `K`, `M`, `G`, or `T`, or `5%` to `100%`, or `infinity` |
| `MemorySwapMax` | The same forms without a least value, so also `0` |
| `TasksMax` | At least 16 without a suffix, or `5%` to `100%`, or `infinity` |
| `LimitNOFILE` | At least 256, or `infinity`. With `soft:hard`, the hard limit is not less than the soft one |
| `StartLimitBurst` | At least 1 |
| `TimeoutSec`, `TimeoutStartSec`, `TimeoutStopSec` | `1s` to `365d`, or `infinity` |
| `AccuracySec`, `RandomizedDelaySec`, `RestartSec`, `StartLimitIntervalSec` | `0s` to `1d` |
| `Persistent` | `true` or `false` |

A time is one number with `ms`, `s`, `min`, `h`, or `d`, and a number without a unit is refused.

`Options` is only for a tmpfs and replaces all options of the unit. It must have `nosuid` and `nodev`. `noexec` is your choice, because
installers and builds often run programs in `/tmp`. The other options are `noatime`, `nodiratime`, `relatime`, `strictatime`, `lazytime`, `noswap`, `usrquota`,
`x-systemd.graceful-option=usrquota`, `size` with at least `16M` or `5%`, `nr_blocks` with at least 4096, `nr_inodes` with at least 1024, and `mode`.
Each can stand there once. A mode that lets the group or others write must be sticky, such as `1777`. Write a percentage with one `%`; the command doubles it for `Options`.

## Marker files

`marker-files` creates an empty file of root with the permissions `0644` at one of two built-in paths, and no setting adds another path.
`/etc/containers/nodocker` turns the notice of the `docker` command of Podman off, and `/etc/cloud/cloud-init.disabled` keeps cloud-init from
running at the next start. A present file of root counts whatever it holds, and stays. A link, a file of another owner, and a file that others can
write to stop the command. A path that is no longer declared stays.

## Packages for the processor

`cpu-packages` installs the microcode package of the processor's vendor on a physical host. No setting can name another package. In a virtual machine, in a container, in WSL, and with a vendor that is not
declared, there is nothing to do. It installs without recommended packages, never removes one, and does not refresh the package lists, so run
`apt-get update` before it on a new host. The installation may take 15 minutes. Microcode takes effect at the next start of the host.

No test runs a real `dconf`, `usermod`, `systemctl`, or `apt-get`, or creates a file as root.

## Guest VM

`guest-vm` creates one virtual machine with its own kernel and disk, for work that you do not trust with the host. The guest has no route to the
internet: it reaches only a proxy on the host, which opens tunnels to port 443 of the allowed domains, and only the host reaches its SSH server.

The steps run in this order, and each needs the one before it: `sources`, `range`, `volume`, `storage`, `bridge`, `firewall`, `access`, `proxy`, `key`, `machine`, and
`host-key`. A plan of a new host lists all of them, and says for some that they need the address of the bridge first.

The command installs no package. A step without its program stops with "Install /usr/bin/incus first." Declare the repository of the vendor and
the packages for the `syspackages` command of the [packages tool](../SharedKernel.Packages.Tool/README.md), which pins the key of the repository:

| Step | Programs |
| --- | --- |
| `range` | `/usr/sbin/ip` |
| `volume` | `/usr/sbin/lvs`, `/usr/sbin/lvcreate`, `/usr/sbin/cryptsetup`, `/usr/sbin/wipefs` |
| `storage` | `/usr/bin/incus`, `/usr/sbin/zpool`, `/usr/sbin/wipefs` |
| `firewall` | `/usr/sbin/ufw`, which the [`ufw`](#usage) command enables |
| `proxy` | `/usr/sbin/squid` of version 5 or later, because the [release notes](https://www.squid-cache.org/Versions/v5/RELEASENOTES.html) of version 5 make the rule `CONNECT` a built-in one |
| `key` | `/usr/bin/ssh-keygen` |

- **Encrypted volume.** Root creates the key of the volume, and the key never leaves root. The command formats only a volume that the same run created
  and that has no signature, and checks both again right before the format. A volume that exists without its line in `/etc/crypttab` is never touched.
  When a run stopped between the creation and that line, check that the volume is empty, remove it, and run the command again. The line must have the UUID
  of the encryption of the volume, and an unlocked device must lie on that volume. The table is replaced by a rename, and `/etc/crypttab.before-workstation`
  keeps the previous one. An existing key file is used and never replaced, and it must be a file of root with the permissions `0400`.
- **Named device.** Root checks before the first change and again right before the use that `source` is a block device, that no other device and no
  mount uses it, and that it has no signature.
- **Bridge.** A bridge that exists keeps its address, and everything else follows from that address. A new one needs a range that no route touches. A route of another
  interface inside the range takes traffic away from the bridge and stops the run. A wider route, such as that of a VPN, is only a note. The two
  halves `0.0.0.0/1` and `128.0.0.0/1` count as the default route. The command reads the routes of every table, but it does not report a default route in another table than `main`. The new bridge has no address translation, no routing,
  no IPv6 address, and no name server.
- **Present bridge or guest.** The command compares the isolation of a bridge and a guest that exist with that of new ones: the settings of the bridge with
  its network rules and tunnels, and of the guest the network rules, the default actions, the address filters, the profiles, and every setting that starts with `raw.`. A guest has only the
  network device and the three disks that this command gives it. A difference stops the run and is named, and the command does not change it.
- **Firewall.** ufw must be active and refuse incoming traffic by default, because the network of the host is open without it. Three ufw rules follow from the bridge and the port of the proxy: they allow DHCP and
  the proxy, and refuse everything else that comes in on the bridge. The command puts them before every rule that could let the guest in, also before one like `ufw allow 53`, and
  puts them back when such a rule comes first later. They need no entry in `ufw`, and that section leaves the bridge to them.
  A rule that is right stays where it is. ufw cannot move a rule, so one that must move is missing for a moment, and a failure says whether it is back. A row of ufw
  before these rules that the command does not understand stops the run.
- **Network rules.** The provider refuses everything else between the guest and the network, and the command sets its rules back to exactly two. The provider always lets the
  guest ask the host for DNS and DHCP, whatever the rules say, so only ufw keeps the guest from a name server on the host.
- **Port of the proxy.** The step `firewall` is blocked, in a plan and an apply, while another program listens on the address and port of the proxy, or on that port
  of every address. The message names both. Stop that listener first; until then the command adds no rule that lets the guest reach it. Rules of an earlier run stay. The steps before it can already have run. The step
  `proxy` checks again before it writes a file or starts the unit.
  A listener on every IPv6 address (`[::]`) counts too, also one that takes only IPv6, because the host does not tell the two apart.
  While `squid.service` runs, a listener there counts as that service, and the step `proxy` stops it before it checks again. Until then a guest that already runs can
  reach what listens there, so stop `squid.service` yourself first when such a guest must not.
- **Proxy.** It runs as its own unit, `guest-<name>-proxy.service`. The unit `squid.service` of the package, which would listen on every address, is turned off.
  It allows only names: a request for an IP address is refused, and squid looks up no name for an address. It also refuses an
  allowed name that leads to a loopback, private, shared, link-local, reserved, or multicast address, to one that NAT64 or 6to4 translates, or into the network of the bridge, and a name that has no address. The unit can write only to the directories of squid.
  The access log in `/var/log/squid` grows with every request of the guest, so set up its rotation. A rotation that comes with squid does not signal this unit.
- **Guest.** It is protected against deletion only after it started. A guest without that protection is one whose creation stopped, and the
  command says how to delete it. A changed image, size, or cloud-init file does not change a guest that exists.
- **Host key.** The provider reads it from the guest without the network, after the first start ended, and `known_hosts` in `access.directory` records it. An apply
  replaces the record when the key changed and prints both fingerprints. The change needs `--allow-elevation`, because only root can ask the
  provider.

Text from the guest, from the provider, and from a failed program is cut to 200 characters, and every unusual character in it is printed as `\uXXXX`.
Every command in the guest has a time limit of 15 seconds, and an answer of more than 1 MiB counts as no answer. An apply waits at most `firstBootMinutes` and two answers for the first start.

### Cloud-init data

The template starts with the line `#cloud-config`, and `{{name}}` stands for a variable. Another name than these and those of `includes` stops the run
before the first change:

| Variable | Value |
| --- | --- |
| `sshKey` | The public key that the host logs in with. |
| `proxyUrl` | `http://` with the address and the port of the proxy. |
| `allowedDomainsJson` | The allowed domains as a JSON list. |
| `guestUser`, `persistentMount` | The values of `guest.user` and `storage.persistentMount`. |

The data must never hold a secret. The provider and the guest keep it as text. While the guest is created, a file in `XDG_RUNTIME_DIR` with mode `0600`
passes it to the provider on standard input. It is limited to 64 KiB. An image without cloud-init works, but then nothing sets the guest up.

### Token

`guest-vm token` creates an installation token of a GitHub App for the declared repositories and permissions and puts it into the guest. The token lives for an
hour, so run the command from a timer. It needs no `sudo`. `--credentials` names the directory with `github-app.pem` and `github-app.json`, as the
[github-app tool](../SharedKernel.GitHubApp.Tool/README.md) writes them; without it, they are in `access.directory`.

- No token is created before everything that the delivery needs is checked: exactly one recorded host key, the private key, the program of SSH, one IPv4 address of the
  bridge, and a guest that answers. The two files of the GitHub App must be files of the account, no links, that nobody else can read,
  in a directory with mode `0700` that is no link.
- A token is not sent when GitHub does not list its repositories, or says that it can reach more repositories or do more than the section declares. The command does not
  revoke such a token, which expires within an hour.
- SSH reads no configuration file, uses only the key and the record of `access.directory`, and connects through `guest-vm connect`.
- The token is never an argument, a message, or a file of the host. SSH passes it on standard input to a program in the guest, which writes a new file with mode `0600` and
  renames it when the whole token arrived, so a reader never sees a part of it.

```ini
[Service]
Type=oneshot
WorkingDirectory=/home/example/machine-config
ExecStart=/usr/bin/dotnet tool run workstation -- guest-vm token
```

`guest-vm connect <device> <IPv4 address> <port>` relays standard input and output. The kernel lets its connection leave only through that device, whatever the
routes say, and only to an address in the one IPv4 network of the device. It takes no name, because a name server would decide where it leads. For your own login, use it as `ProxyCommand` of SSH.

### Remove a guest

No command removes a guest. These commands do it for the example above. The last one destroys the volume and everything on it:

```sh
sudo incus config set sandbox security.protection.delete=false
sudo incus delete --force sandbox
sudo incus storage volume delete sandbox sandbox-persist
sudo incus storage delete sandbox
sudo incus network delete sandboxbr0
sudo incus network acl delete sandbox
sudo systemctl disable --now guest-sandbox-proxy.service
sudo ufw delete allow in on sandboxbr0 to any port 67 proto udp
sudo ufw delete allow in on sandboxbr0 to any port 3128 proto tcp
sudo ufw delete deny in on sandboxbr0
sudo cryptsetup close sandbox-vm
sudo wipefs --all /dev/vg0/sandbox
sudo lvremove vg0/sandbox
```

Then remove the line `sandbox-vm` from `/etc/crypttab`, the files `/etc/systemd/system/guest-sandbox-proxy.service`, `/etc/squid/guest-sandbox.conf`, and
`/etc/sandbox-vm/luks.key`, and `known_hosts` in `access.directory`. Without `wipefs`, a new volume at the same place can show the old signature, and the command
then refuses to format it. To create only the guest again, run the first two commands and then `guest-vm apply`, which keeps the persistent volume.

### Check on a real host

The tests use stand-ins for every program of the host. Check these on the first run:

| Check | Command | Expected |
| --- | --- | --- |
| The bridge has the derived address only | `ip -4 -brief addr show dev sandboxbr0` | One address, that of the bridge |
| A second run changes nothing | `dotnet workstation guest-vm apply --allow-elevation` | Only `nothing to change`, exit code 0 |
| The network rules have the compared form | `sudo incus query /1.0/network-acls/sandbox` | One rule in `egress` and one in `ingress` |
| Only allowed domains are reachable | In the guest, `curl` for an allowed and for another domain | Only the first works |
| A name of an address opens nothing | In the guest, `curl --proxy http://172.30.5.1:3128 https://<address>` for an address whose PTR record is an allowed name | 403 from the proxy, and no query for the PTR record |
| An allowed name with a local address opens nothing | Point an allowed name to `127.0.0.1` in `/etc/hosts` of the host, restart the unit of the proxy, then use `curl` for it in the guest | 403 from the proxy. Remove the line afterwards |
| The guest reaches no name server on the host | `sudo ufw allow 53`, an apply, then in the guest a DNS query to `172.30.5.1` | No answer, and `sudo ufw status numbered` lists the three rules of the bridge first. Delete the rule afterwards |
| The restricted unit of the proxy starts | `systemctl show guest-sandbox-proxy.service -p ActiveState -p ProtectSystem`, and the access log after a request | `active` and `strict`, and a new line in the log |
| Changed network rules reach a running guest | Add a rule with `sudo incus network acl rule add`, then run an apply | The rule is gone without a restart of the guest |
| The state of the first start is readable | `sudo incus exec sandbox -- cloud-init status --long` | `status: done`, or `extended_status` beside `status: error` |
| A command that does not end is stopped | `sudo timeout --signal=TERM --kill-after=2 15 incus exec sandbox -- sleep 600` | Ends after at most 17 seconds with 124 or 137 |
| The proxy starts with the host | Restart the host, then `systemctl status guest-sandbox-proxy.service` | Active |
| The token arrives | `dotnet workstation guest-vm token` | Exit code 0, and the file in the guest is new |
| Another host key is refused | Change `known_hosts`, then run `guest-vm token` | An error, and no new file in the guest |

## Another machine

`remote` sets up a machine from your own computer, when the machine has no access to the repository that describes it. Each machine has a
directory below the root of that Git repository, with its own `.config`, and `--root` names it. Its `remote` section names the machine:

```json
"remote": { "host": "example-box", "directory": ".local/share/machine-config" }
```

The command compares four things in this order. An apply changes the first three, and each needs the one before it:

| Step | What it compares | What an apply does |
| --- | --- | --- |
| `remote-files` | The SHA-256 of each file in `<directory>/files` | Sends the files, checks that they arrived complete, and exchanges the directory. `<directory>/previous` keeps the replaced one, until the next exchange |
| `remote-dotnet` | The .NET SDK that `global.json` pins | Runs `scripts/bootstrap-dotnet.sh`, which installs into `~/.dotnet` |
| `remote-tools` | The tools that the profile pins | Runs `scripts/bootstrap-tools.sh`, which installs into `~/.dotnet/tools` and keeps the packages in `<directory>/feed` |
| `remote-settings` | The settings of the profile, with `workstation converge plan` of the machine | Nothing. Run `workstation converge apply` on the machine yourself |

- It sends the directory of the machine, `global.json`, and the two scripts, with the content that the current commit stores. Filters and attributes of Git do not
  change it, so a file that a filter encrypts arrives encrypted. Changes without a commit in one of them stop the command, and so does a link or a submodule.
  Only the content counts, not the executable bit. The baseline profiles `sdk-bootstrap` and `tool-bootstrap` of the
  [repository tool](../SharedKernel.RepoConfig.Tool/README.md) write the two scripts.
- The files must hold no secret. Every program of the login can read them on the machine.
- `<directory>` belongs to the command, so name one that has nothing else in it. An apply moves a file that you add or change in `files` to `previous`, and the plan names it first.
- A plan sends the files to a temporary directory of the machine and removes it again. It can also download the pinned CI tool there. It compares
  the settings only when the files and the tools match.
- The settings are compared without `sudo`, `--device`, `--assets`, and `--secrets-root`. The output names the sections that the machine did not compare. A
  section whose plan needs `sudo`, such as `ufw`, ends the command with exit code 2.
- When the machine lacks a program that `scripts/bootstrap-dotnet.sh` needs, the plan names it and still lists the SDK as missing. The apply then fails.
- SSH uses your own configuration: the address, the user, the key, and `known_hosts`. It never asks a question and refuses an unknown host key, so connect once
  yourself first. It forwards no port and no agent, and shares no connection.
- The machine needs Linux or macOS with `tar`, `mktemp`, `sha256sum` or `shasum`, and what the two scripts need: `awk`, `curl`, `jq`, and `unzip`, all on the `PATH` of a session
  without a terminal. The login shell must be a POSIX shell, `zsh`, or `fish`. The command uses no `sudo` there.

After an interrupted connection, run the command again: every step compares first. An installation can go on on the machine without the connection. Until it ends,
another apply stops, because `<directory>/lock` exists. When the machine itself stopped during an apply, remove that empty directory. When the exchange of the
files was interrupted, `previous` has the former files, and the next apply sends the files again and keeps `previous`.

The tests run the shell scripts of the command in a real shell, with fake versions of the two bootstrap scripts, and a script in the place of `ssh`. No test connects to another machine.

## Behavior

- `units` reloads the user manager before it starts a unit, and never stops or disables one.
- `power` never selects another power scheme, and stops when another one becomes active.
- `hyperv-firewall` accepts an address of the address command only when it is in a declared range and an active network interface has it,
  and checks this again before each write. A rule with the declared display name gets the declared addresses, for example after a network
  was added, and the plan names the addresses that it has now. An existing rule with other settings stops it before the first change. A rule
  that is no longer declared stays open: remove it with `Remove-NetFirewallHyperVRule -Name <name>` in an elevated Windows PowerShell.
- `loopback-order` never changes another prefix policy, and stores its own only when all others are stored.
- `dynamic-ports` changes only the TCP range, and `tailscale` only the unattended mode.
- `ufw` adds the missing rules first and enables ufw only when all of them were added. It keeps every other rule, and leaves the rules
  for the bridge of a declared [`guestVm`](#guest-vm) to that section: an entry whose `from` is in the network of the bridge is refused. An earlier rule
  that decides the same traffic in another way stops it before the first change. For a rule with `from`, that includes every earlier rule
  for the port from anywhere or from an overlapping network. An earlier rule for a range or list with the port, for one interface, for one
  address of the host, or for one port of the source counts too, and so does a row that names the port in a way that the command does not
  understand. An application profile whose name does not contain the port is not recognised unless `aliases` names it.
- `lan-route` adds one routing rule to the active connection of the local network, and stops before the first change when another rule has the same priority.
- `libvirt-network` changes a network only while libvirt has no guest, running or not, and only when the network has a stored
  definition, which it keeps.
- `podman prune` refuses an engine that is remote or not rootless, and ignores `CONTAINER_HOST` and `CONTAINER_CONNECTION`.

## Exit codes

| Code | Meaning |
| --- | --- |
| 0 | The host matches the declaration, `wsl health` found no problem, `private-files status` or `git-credentials status` found the delivery, or the command did its work. |
| 1 | `plan` found a difference or could not compare a document, a change failed, the host still differs after `apply`, `private-files status` or `git-credentials status` found no such delivery, `wsl health` found a problem, or `authorized-keys match` printed on standard output that the keys differ. |
| 2 | The request was refused or the state cannot be known: a missing section, another operating system, missing elevation, a conflict, a document that is not valid or cannot be verified or decrypted, or credentials of `sudo` that may still be cached. |
| 3 | `converge` or `authorized-keys match` needs a vault item, and the vault is locked. Nothing changed. Unlock the vault and run the command again. |
| 75 | Only `guest-vm token`: GitHub or the guest did not answer. A later run may pass. A connection that the host does not allow, a failure of TLS, and a refused host key exit with 2. |

`guest-vm connect` exits with 0 when the connection ended, with 1 when the guest does not answer, and with 2 for an invalid target or a connection that the host does not allow. An apply of
`guest-vm` exits with the code of the first step that did not succeed.

A command line that does not parse exits with 1, and so does a canceled run that ends in time. `gh-bridge` exits with the code of the program that it becomes.
`git-keyring` exits with 0 also when it has no answer for Git, as the [keyring helper](#keyring-helper) describes.
`git-token-file` does the same when Git asks for another address or user.

## Package identity

The package is `PandaBear.SharedKernel.Workstation.Tool`, the assembly is `SharedKernel.Workstation.Tool`, and the command
is `workstation`. The engine is `PandaBear.SharedKernel.Workstation`.
