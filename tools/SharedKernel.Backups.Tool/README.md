# PandaBear.SharedKernel.Backups.Tool

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Checks the [restic](https://restic.net/) backups that a repository declares in `.config/sharedkernel-backups.json`. `status` reports whether the
latest snapshots are recent enough, `restore-proof` restores declared files and checks them, `catalog` checks that a list of what a new machine needs
agrees with the backups, `task` installs a scheduled backup on Windows, and `credentials` writes the credential file of that backup from a vault.

## Prerequisites

| Command | Needs |
| --- | --- |
| `status`, `restore-proof` | Linux and a restic program with the declared SHA-256 |
| a proof with a `reader` | also the program of the [reader](#application-readers) |
| the same with `--fleet` | also an unlocked vault program, except with `--local-env`; for an [encrypted inventory](#fleet-inventory) also `sops` and an age identity file |
| `catalog` | nothing else, on any system and from any account; `~` and `$HOME` need a declared [home directory](#home-directory) |
| `report` | a readable report file, on any system |
| `task plan` | Windows x64 with Windows PowerShell |
| `task apply` | the same in an elevated terminal, and a restic program |
| `credentials` | Windows with a WSL distribution that has an unlocked [vault program](#credentials-from-a-vault), and no elevated terminal |

## Installation

Install a validated candidate as a local tool from a trusted feed. Add the feed to `NuGet.Config`, map `PandaBear.SharedKernel.*` to it, and map
every other package, for example `*`, to the existing source.

```text
dotnet tool install PandaBear.SharedKernel.Backups.Tool --version <validated-candidate-version>
```

## Usage

```text
dotnet backups status
dotnet backups status --fleet
dotnet backups status --fleet --verbose
dotnet backups status --fleet --local-env
dotnet backups restore-proof home
dotnet backups restore-proof home --snapshot 0000000000000000000000000000000000000000000000000000000000000000
dotnet backups restore-proof home --target /srv/restored
dotnet backups restore-proof home --keep
dotnet backups restore-proof desktop --fleet --root ../machine-config
dotnet backups catalog check
dotnet backups catalog show linux Notes
dotnet backups catalog check --inventory-stdin
dotnet backups catalog show android Authenticator --inventory-stdin
dotnet backups task plan
dotnet backups task apply --restic restic.exe
dotnet backups credentials plan
dotnet backups credentials apply
dotnet backups --help
```

Each line of the output has a verdict, a name, and an explanation. With `--verbose` (`-v`), `status` and `restore-proof` also write lines with `detail`
in place of the verdict: `credentials: vault` or `credentials: credential file` for each checked repository, a `path:` for each path of its snapshot, and the
`reason:` and `blocked by:` of a dormant machine. No detail is a password, the name of a vault item, or the content of a file. Control, format, line separator, and
paragraph separator characters, and halves of a surrogate pair, are written as escapes such as `\u001B`. `catalog show` instead prints one `property: value` line for each property of the entry, also of a private one.

With `--fleet` the passwords of a machine come from these places:

| Command | Without an option | With `--local-env` |
| --- | --- | --- |
| `status --fleet` | the credential file of `sources` with exactly this repository, else the first one of the same account on the same server, else the vault | only these files |
| `restore-proof --fleet` | only the vault, so that the proof also shows that the vault has what a recovery without the machine needs | only these files |

`--local-env` never starts the vault program. A machine without a matching file is refused with exit code 2, and the others are still checked. The option is an error
without `--fleet`.

A credential file of another repository of the account surely has the right password only for the account. When the password of the repository differs, `status --fleet` refuses the machine and
does not try the vault. Declare a source with a credential file of exactly this repository, or use `restore-proof --fleet`, which reads the vault.

`restore-proof` removes the restored files, unless one of these options keeps them. It then prints a line with the verdict `kept` and the path of the directory
before the restore starts, and the directory stays also when the restore or a check fails:

| Option | Keeps the files in |
| --- | --- |
| `--target DIR` | `DIR`, an absolute path. It is created with mode 0700, or it is an empty directory of the account with that mode and not a link. The directory above it must exist. |
| `--keep` | The directory for temporary files that is removed otherwise. It is refused together with `--target`, which always keeps the files. |

A directory that keeps files must be outside the home directory, the repository, and the `root` of every entry of `sources`, also when it is reached through a link, because the next
backup would contain it otherwise. A target must not be a `root` that does not exist yet either. No other account may be able to replace the directory. Only the roots in `sources` are
compared: the declared root of a machine of the fleet is not, even when that machine is the current one. A root that is a link to `/` is not compared either, because no directory is outside
of it. The next backup of a root that is not compared can contain the directory, unless an exclude leaves it out or you delete it first.
**It holds the restored files in plain text, also passwords and private keys. Delete it when you are done; the tool never does.**

| Exit code | Meaning |
| --- | --- |
| 0 | Every backup is current, every file is as declared, the catalog agrees with the backups, the entry was printed, or the task or the credential file is as declared. |
| 1 | A backup is stale or missing, a restored file is missing or differs, `catalog check` found a problem, or `task plan` or `credentials plan` found a difference. Also a command line that does not parse. |
| 2 | The command was refused, failed, or was canceled, so the state is not known. Also a file or an exclude pattern that is not valid, a private inventory that is not valid or comes from a terminal, and a name that the catalog does not have. |

The worst finding decides the exit code.

## Backup report

`report` checks the report that a backup leaves, such as `last-run.json` of the [scheduled Windows backup](#scheduled-task). It runs on
any system that can read the file, also on another machine that gets a copy or a share of it. It reports a report that is missing, unreadable,
older than `maxAgeDays`, or not of a complete backup, with exit code 1.

```jsonc
"report": { "path": "<absolute path>", "maxAgeDays": 3, "notifyAddress": "https://notify.example.invalid/<topic>" }
```

With `--notify` it reads `{ "address": "...", "token": "..." }`, or a `user` and a `password`, as JSON from standard input and sends the problem
there. `address` and `user` of the document take the place of `notifyAddress` and `notifyUser`. The problem names no file.

```sh
decrypt-notification | dotnet backups report --notify
```

## Configuration

The file is strict JSON: `version` must be `1`, and an unknown or repeated property is an error. Every section is optional, and a command fails when
the section that it needs is missing.

```json
{
  "version": 1,
  "maxAgeDays": 3,
  "restic": {
    "path": "~/.local/bin/restic",
    "sha256": "0000000000000000000000000000000000000000000000000000000000000000"
  },
  "sources": [
    {
      "name": "home",
      "environmentFile": "~/.config/restic/restic.env",
      "root": "~",
      "home": "/home/example",
      "excludeFile": "config/restic-excludes.txt",
      "proofs": [
        { "path": "notes/kept.txt" },
        { "path": "notes/fixed.txt", "sha256": "0000000000000000000000000000000000000000000000000000000000000000" },
        { "path": "notes/index.json", "content": "json", "member": "*" },
        { "path": "notes/logins.yaml", "content": "yaml", "member": "logins/*/url", "memberOrigin": "https://git.example.invalid" },
        { "path": "notes/sync/cert.pem", "syncthingDevice": "AAAAAAA-AAAAAAA-AAAAAAA-AAAAAAA-AAAAAAA-AAAAAAA-AAAAAAA-AAAAAAA", "syncthingKey": "notes/sync/key.pem" },
        {
          "path": "notes/sync/config.xml",
          "content": "xml",
          "member": "configuration/device/@id",
          "memberEquals": "AAAAAAA-AAAAAAA-AAAAAAA-AAAAAAA-AAAAAAA-AAAAAAA-AAAAAAA-AAAAAAA"
        },
        { "path": "notes/template.txt", "equalsFile": "config/template.txt", "equalsFileRequired": false },
        { "path": "notes/NuGet.Config", "reader": "nuget-sources" }
      ]
    }
  ],
  "fleet": {
    "inventory": "secrets/backups.sops.json",
    "server": "https://backup.example.invalid",
    "ageIdentityFile": "~/.config/example/identity.txt",
    "vault": { "program": "/usr/bin/rbw", "accountPasswordField": "password", "repositoryPasswordField": "password" },
    "proofs": [
      { "machine": "desktop", "root": "C:\\Users\\example", "proofs": [{ "path": "notes/kept.txt" }] }
    ]
  },
  "windowsTask": {
    "name": "Example backup",
    "source": "Example.Backup",
    "directory": "C:\\Program Files\\Example Backup",
    "resticSha256": "0000000000000000000000000000000000000000000000000000000000000000",
    "repository": "https://backup.example.invalid/desktop/files",
    "account": "desktop",
    "credentialFile": "C:\\Users\\example\\AppData\\Local\\restic\\restic.env",
    "root": "C:\\Users\\example",
    "excludes": ["*.vhdx", ".ssh", ".gnupg"],
    "startTime": "12:00",
    "randomDelayMinutes": 60,
    "vault": {
      "distribution": "Example-Linux",
      "program": "~/.local/bin/rbw",
      "accountPasswordItem": "desktop account",
      "accountPasswordField": "password",
      "repositoryPasswordItem": "desktop repository",
      "repositoryPasswordField": "password"
    }
  }
}
```

| Property | Meaning |
| --- | --- |
| `maxAgeDays` | The largest age of the latest snapshot, 3 without a value. A source can have its own. |
| `restic.path`, `restic.sha256` | The approved program. A private copy with this digest runs, never the file itself. |
| `restic.certificateAuthority` | Optional file with the certificate authorities of the server. |
| `sources[].environmentFile` | The credential file, see below. |
| `sources[].root` | The directory that the snapshots must hold. |
| `sources[].home` | The home directory of the account that makes the backup, as an absolute path. Only `catalog check` uses it, see [Home directory](#home-directory). |
| `sources[].excludeFile` | Optional file with the excludes of the backup, relative to the repository root, see [Exclude patterns](#exclude-patterns). |
| `proofs[].path` | A file below the root that must be in the snapshot. |
| `proofs[].sha256` | The digest that the restored file must have. |
| `proofs[].syncthingDevice` | Instead of a digest: the Syncthing device ID that the restored certificate must have. |
| `proofs[].syncthingKey` | Only with `syncthingDevice`: another file below the root, which is restored too. It must be the private key of the certificate, not a link, have mode 0400 or 0600 and at most 64 KiB. |
| `proofs[].content` | Instead of a digest: the format whose syntax the restored file must have, `json`, `jsonc` (comments and trailing commas are allowed), `xml`, or `yaml`. The file has at most 16 MiB. JSON is UTF-8 and at most 64 levels deep. XML is at most 256 levels deep and has no document type definition. See [YAML](#yaml) for its limits. |
| `proofs[].member` | Only with `content`: a [member](#members) that must have a value. |
| `proofs[].memberOrigin` | Only with `member`: an HTTPS origin such as `https://git.example.invalid`. One text at the member must be an address with this origin and nothing else but a `/` at the end. |
| `proofs[].memberEquals` | Only with `member`, and not with `memberOrigin`: a line of at most 1024 characters that one text at the member must equal exactly. It stands in the configuration in plain text, so never use a secret. |
| `proofs[].equalsFile` | Instead of a digest: a file of at most 16 MiB, relative to the repository root, that the restored file must equal byte for byte. An empty one is refused with exit code 2. |
| `proofs[].equalsFileRequired` | Only with `equalsFile`: `false` reports a difference and lets the proof pass. `true` without a value. |
| `proofs[].reader` | Instead of a digest: the [application](#application-readers) that must read a copy of the restored file. |
| `fleet.inventory` | The [inventory](#fleet-inventory), relative to the repository root: `*.sops.json` with `ageIdentityFile`, another `.json` file without it. |
| `fleet.ageIdentityFile` | The file with the age identity that decrypts the inventory. Without it, the inventory is a plain file. |
| `fleet.server` | The HTTPS address that the `server` of the inventory must have, with the same path. |
| `fleet.vault.program` | The absolute path of the vault program. A bare name is an error, because the `PATH` of the caller would choose the program. It is called with `unlocked`, and with `get --field FIELD -- ITEM`. |
| `fleet.vault.*Field` | The fields with the password of the account and of the repository, `password` without a value. |
| `windowsTask.workerSha256` | Optional: the digest of a [worker](../SharedKernel.Backups.Worker/README.md) of your own build, which `--worker` names. Without it `task` installs the worker of the tool package, whose digest covers it. |
| `windowsTask.root`, `windowsTask.credentialFile` | The directory to back up and the [credential file](#credentials-from-a-vault), as absolute paths on a drive, or as `~` or below `~/` or `~\`, see [Home directory](#home-directory). |
| `windowsTask.vault.distribution` | The name of the WSL distribution with the vault: up to 128 letters, digits, spaces, and `-_.` characters. |
| `windowsTask.vault.program` | The Linux path of the vault program, absolute or below `~/`, the home directory of the default user of the distribution, without quotes, backslashes, `:`, and `=`. It is called like `fleet.vault.program`. |
| `windowsTask.vault.*Item` | The names of the vault items with the password of the account and of the repository, never the passwords. |
| `windowsTask.vault.*Field` | The fields with these passwords, `password` without a value. |
| `fleet.proofs[]` | The files that `restore-proof --fleet` compares for a machine, and the root of its backup. |

A proof has at most one of `sha256`, `syncthingDevice`, `content`, `equalsFile`, and `reader`. Without one, the restored file must only not be empty. The
output names the kind of failure and never the content.

A private key is checked in the process, which needs an ECDSA or RSA key. Syncthing can use Ed25519 too, which .NET does not support: such a proof is
refused with exit code 2, because the key is then neither right nor wrong. Without `syncthingKey`, only the certificate is checked, whatever its key is.

### Members

`member` has up to 16 segments that are separated by `/`, from the root of the file. `*` is any member of an object or any element of an array; another segment
is the exact name of a member and never the number of an element. A name with a `/` cannot be written. The proof passes when at least one match has a value: a text that is
not blank, a number, `true`, `false`, or an object or array that is not empty.

In XML the first segment is the root element, names are compared without their namespace, and the last segment can be an attribute. An element has a value when it has
an attribute, a child element, or a text that is not blank.

| `member` | Passes when |
| --- | --- |
| `*` | a JSON or YAML file has a member with a value |
| `configuration/device/@id` | the configuration of Syncthing has a device with an ID. With `memberEquals`, as in the example, that device is in it. |
| `logins/*/url` | a login of a list has an address |

### YAML

The file must be UTF-8 and one document whose root is a mapping, at most 1 MiB and 64 levels deep. An alias and a repeated name are not accepted. The check uses the
[reader](../../src/SharedKernel/SharedKernel.ConfigurationFiles/README.md#site-yaml) of the configuration files, which supports a subset of YAML and does not tell what it does not support from
what is wrong. `not valid YAML of the supported subset` can therefore also be reported for a valid file. A file that is too large, has an alias, or has another root has a message of its own.

### Application readers

| `reader` | Program | Passes when the program |
| --- | --- | --- |
| `nuget-sources` | `dotnet` with an SDK | lists a package source of the `NuGet.Config` |
| `zoxide` | `zoxide` | lists a directory of the `db.zo` |
| `flatpak-override` | `flatpak` | prints the name of a known permission. The last segment of `path` must be the application ID, such as `org.example.App`, of at most 217 characters. |

Settings choose only one of these names, never a program or an argument. The program gets a copy of the file in a new private home directory, a cleared environment, and at most one minute.
Flatpak prints the file without checking the permissions in it, so this proof does not show that their values are valid.

The program is taken from `/usr/bin`, never from `PATH`. `dotnet` is first taken from the host that runs the tool, and `zoxide` that is not in `/usr/bin` from `.cargo/bin` or `.local/bin`
of the home directory. Every directory above it and the file itself must be such that only root and the account can change
them. A program that is missing, does not start, or does not end in time is refused with exit code 2. A file that the program does not read fails.

### Catalog

`.config/sharedkernel-backup-catalog.json` lists what a new machine needs and where it comes from. It is read like the configuration: strict JSON
of at most 1 MiB, not through a link. This example agrees with the configuration above.

```json
{
  "version": 1,
  "entries": [
    { "name": "Notes", "platform": "linux", "path": "~/notes", "source": "backup" },
    {
      "name": "Editor",
      "platform": "linux",
      "path": "~/.config/editor.json",
      "source": "declared",
      "declaration": "config/editor.json",
      "check": "Open a file. The colors are dark.",
      "packages": { "apt": ["example-editor"], "npm": ["example-editor-plugins"] }
    },
    { "name": "Editor", "platform": "macos", "path": "~/Library/Editor/editor.json", "source": "excluded", "recovery": "Choose the dark colors.", "packages": { "brew_cask": ["example-editor"] } },
    { "name": "Cache", "platform": "linux", "path": "~/.cache", "source": "excluded", "recovery": "Programs fill it again." },
    { "name": "Notes", "platform": "windows", "path": "C:\\Users\\example\\notes", "source": "backup" }
  ],
  "reinstallOnly": [
    { "name": "Viewer", "packages": { "flatpak": ["org.example.Viewer"], "winget": ["Example.Viewer"] } },
    { "name": "Runtime", "packages": { "pinned": ["example-runtime"] }, "platforms": ["linux", "windows"] }
  ],
  "exclusions": [
    { "platform": "linux", "pattern": "$HOME/.cache", "reason": "Large.", "recovery": "Programs fill it again." },
    { "platform": "linux", "pattern": "*.iso", "reason": "Large.", "recovery": "Download the image again." },
    { "platform": "windows", "pattern": "*.vhdx", "reason": "Large.", "recovery": "Create the disk again." },
    { "platform": "windows", "pattern": ".ssh", "reason": "Secret.", "recovery": "Create a new key." },
    { "platform": "windows", "pattern": ".gnupg", "reason": "Secret.", "recovery": "Import the key from the vault." }
  ]
}
```

| Property | Meaning |
| --- | --- |
| `entries[].name` | The name, which is unique for the platform. |
| `entries[].platform` | `linux` or `wsl` for the backups of `sources`, `windows` for that of `windowsTask`, or `macos` or `android`, for which no backup can be declared. |
| `entries[].path` | A file or directory, as an absolute path or below `~/`, on Windows also `~\`. On Android it is any line of text, because the settings of an app often have no path. |
| `entries[].source` | `backup`, `declared` in a file of the repository, or `excluded` from the backup. `backup` is an error on `macos` and `android`. |
| `entries[].recovery` | How the entry is recovered when it is not in the backup. |
| `entries[].declaration` | The file that declares the entry, relative to the repository root. Only for `declared`. |
| `entries[].check` | How to verify the recovered settings. |
| `entries[].packages` | The IDs of the [packages](#packages) of the entry by package manager. |
| `entries[].absentOn` | Why the name has no entry for another platform: an object of `linux` (also for `wsl`), `windows`, `macos`, or `android` to one line of text. An error when the name is on that platform. |
| `reinstallOnly[]` | A `name` whose `packages` are installed again and have no settings to recover. |
| `reinstallOnly[].platforms` | Which of the platforms of its package managers have the name; all of them without a value. Required with `pinned`. |
| `exclusions[].platform` | `linux` or `windows`. An exclusion for `linux` holds for `wsl` too. |
| `exclusions[]` | Every exclude pattern of the backups of the platform, with a reason and how its files are recovered. |

`catalog check` reads no backup. It reports every one of these problems:

- A `backup` entry is below no root of a backup of its platform, or an exclude leaves it out. A pattern that matches every
  child of a directory, such as `notes/*` or `notes/?*`, counts for the directory too, but not as proof for an `excluded` entry.
- An `excluded` entry has no `recovery`, or no exclude matches it. On `macos` and `android` it needs only `recovery`. When backups read the path, an exclude of each of them must match.
- A `declared` entry has no `declaration`, or that file does not exist or is reached through a link.
- `exclusions` lacks a pattern of a backup of the platform, or has one that no backup has. The text must be the same.
- A path or a `syncthingKey` of `proofs`, also of `fleet.proofs`, is not in a `backup` entry of its platform.
- A package manager of an entry also reaches another platform, for which the name has no entry, is not in `reinstallOnly`, and has no reason in `absentOn`. `linux` and
  `wsl` count as one platform, and `pinned` and `snap` do not count.
- Two entries have different sources for the same path, or a `backup` entry is below an `excluded` one. An `excluded` or `declared` entry can be below a `backup`
  one.

A property that is not valid, a repeated name or package, and a pattern that is not supported are errors instead, and stop the check at the first one.

`catalog show` prints the entry of a platform, or that a name is only reinstalled. `wsl` gets the answer for `linux` when it has none of its own.

#### Packages

| Package manager | Platforms |
| --- | --- |
| `apt`, `flatpak`, `snap` | `linux`, `wsl` |
| `cargo`, `npm` | `linux`, `wsl`, `macos` |
| `brew`, `brew_cask` | `macos` |
| `winget` | `windows` |
| `android` | `android` |
| `pinned`, for a package that a file of the repository pins | every one but `android` |

A package manager must exist on the platform of its entry. A package belongs to one name: entries of the same name can repeat it, another name cannot. A name
cannot be in `entries` and in `reinstallOnly` for the same platform. An ID of `android` can be the address that the app is installed from; the case of its host and a `/`
at the end make no difference.

### Private inventory

A list of the installed applications tells much about a person. `--inventory-stdin` adds what must not be in the repository from standard input, for example from a program that
decrypts it. It is strict JSON of at most 1 MiB:

```json
{
  "version": 1,
  "entries": [
    {
      "name": "Authenticator",
      "platform": "android",
      "path": "In the app",
      "source": "excluded",
      "recovery": "Scan the printed codes.",
      "packages": { "android": ["https://apps.example.invalid/authenticator"] }
    }
  ],
  "reinstallOnly": [{ "name": "Weather", "packages": { "android": ["org.example.weather"] } }],
  "installed": { "android": ["https://apps.example.invalid/authenticator", "org.example.weather"], "apt": ["example-editor"] },
  "seeding": [
    { "name": "Authenticator", "source": "https://apps.example.invalid/authenticator", "method": "artifact", "note": "Take the file without services." },
    { "name": "Weather", "source": "https://apps.example.invalid/weather", "method": "server" }
  ],
  "factors": ["Authenticator"],
  "vaultTerms": ["vault", "password manager"]
}
```

| Property | Meaning |
| --- | --- |
| `entries`, `reinstallOnly` | The same as in the catalog. Both files together must follow its rules, also that a name and a package appear once. |
| `installed` | The IDs of what is installed by package manager. `catalog check` needs it, and reports each one that is in no `packages` of the catalog or the inventory. |
| `seeding[]` | Where a new device gets an app from: a unique `name`, the HTTPS address `source`, also unique, the `method` `server`, `artifact`, or `manual`, and an optional `note`. `catalog show` prints it with the entry of this name. With `seeding`, `catalog check` reports each app of `installed.android` whose name has no row, and each row whose name has no `android` package. |
| `factors` | The names of the applications that open the vault. At least one entry with each name must have a `recovery`, and none of them may have one of `vaultTerms`, because the recovery must not need the vault on any platform. |
| `vaultTerms` | The words that show that a recovery needs the vault, without white space at their ends. Case and the composed or decomposed form of a character make no difference. Required with `factors`. |

Every property except `version` is optional, but `catalog check` needs `installed`, so that it cannot pass without a comparison. A list of IDs and `factors` must not be empty. A check
that passes prints how many packages and factors it compared.

**`catalog check` prints only the position of a problem**, such as `inventory installed.android[3]`, and never a name, an ID, an address, or other text of the inventory, so its output can be
in the log of a build server. When a private entry contradicts another one, only the private entry is reported, and the message says only that. A repeated name, a repeated package, and invalid JSON are refused with exit code 2, also
with only their position. `catalog show` prints the chosen entry with its text, so do not run it there with a private inventory.

### Home directory

The result of `catalog check` must be the same for every caller, such as a build server, so it never reads the home directory or a variable of the account
that runs it. `~` and `$HOME` stand for `sources[].home`:

- In the `root` and the exclude file of a source they stand for the `home` of that source. Without it, the check is refused with exit code 2 and names the
  missing property.
- In a `linux` or `wsl` entry of the catalog, `~` stands for the home directory of the sources. The check is refused unless every source declares the same one,
  because an entry does not say which source it is for. An absolute path is always accepted.
- In `windowsTask.root`, `windowsTask.credentialFile`, and a `windows` entry, `~` stands for a profile folder that the check does not know. It compares these paths
  only with each other, so it is refused when only one of `root` and `credentialFile` starts with `~`, when an entry does but `root` does not, and when an exclude starts
  with a drive although `root` starts with `~`. An entry with an absolute path is then below no root. The same goes for a file of `fleet.proofs`, whose `root` is always
  absolute. An exclude that has the name of the profile folder in it is not found.
- In a `macos` entry `~` is the home directory of the Mac. It is not resolved.

`status` and `restore-proof` run on the machine of the backup and use the home directory of the account that runs them, also for the restic program and the
credential file. They do not read `sources[].home`. Run them as the account whose home directory is declared, or write `root` as an absolute path: otherwise
they look for another directory than the one that the catalog describes.

`task` and `credentials` replace the `~` of `windowsTask.root` and `windowsTask.credentialFile` with the profile folder of the account that runs them, so run `task apply`
elevated as the account of the backup, not as another administrator. The profile folder must be on a drive. The installed job has only absolute paths and does not
depend on the environment of the worker. A path such as `~name/file` is refused, and so are `.`, `..`, and empty segments.

### Exclude patterns

The excludes of the Windows backup are `windowsTask.excludes`, which `task apply` installs. This tool does not make the backups of `sources`. The program that does
must pass the file of `excludeFile` to restic as `--exclude-file`; the check cannot see whether it does, or whether it has other excludes. The file has one pattern on
each line. Empty lines and lines that start with `#` are ignored:

```gitignore
# Programs fill it again.
$HOME/.cache
*.iso
```

The check supports a subset of the [patterns of restic](https://restic.readthedocs.io/en/stable/040_backup.html#excluding-files):

| Pattern | Matches |
| --- | --- |
| `name`, `parent/name` | These whole segments at any depth, and everything below them. |
| `/name` | The same only from the root. Not on Windows, where it matches nothing. |
| `$HOME/name` | The same only from the home directory. Only in the exclude file. |
| `C:/name` | The same only on this drive. Only on Windows, where `\` is a separator too. |
| `*`, `?` | Any characters, or one character, of one segment. |
| `**` as a whole segment | Any number of segments, also none. |

A `/` at the end is ignored. Case matters only on Linux.

Every other pattern is an error, because a wrong answer would report a file as backed up that is
not: `!` at the start, `[`, `\` on Linux, other variables than `$HOME`, `~`, `**` in a part of a segment or alone, and an empty, `.`, or `..` segment. On Windows it is also
an error when a pattern or a path has a capital letter that is newer than Unicode 15, because the lower case that restic compares depends on its version.

Unicode can write a character such as `é` composed or decomposed, and the catalog does not show which form the file system has. An exclude that matches a `backup`
entry in one form is therefore a problem, and an `excluded` entry needs excludes that match both forms of each name of the path, in every combination. A path with
more than 64 combinations is refused with exit code 2. On a system without current Unicode data, such as
with `DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=1`, a path or pattern that is not ASCII is refused with exit code 2.

### Credential file

It holds `NAME=value` lines. `RESTIC_REPOSITORY` and `RESTIC_PASSWORD` are required, `RESTIC_REST_USERNAME` and `RESTIC_REST_PASSWORD` are optional,
and any other variable is an error. The repository is `rest:` and an HTTPS address without user information. On Linux the file must belong to the
account and have mode 0600. On Windows it must belong to the account and give access to no other account, also not to administrators.

### Fleet inventory

The inventory lists the machines, encrypted or plain. Both have the same strict JSON format, in which an unknown or repeated property is an error:

```json
{
  "version": 1,
  "server": "https://backup.example.invalid/",
  "machines": {
    "desktop": { "repository": "desktop/files", "accountPasswordItem": "desktop account", "repositoryPasswordItem": "desktop repository" },
    "phone": { "repository": "phone", "accountPasswordItem": "phone account", "repositoryPasswordItem": "phone repository" },
    "spare": { "dormantReason": "stored in a cupboard", "blockedBy": "a new disk" }
  }
}
```

| Property | Meaning |
| --- | --- |
| `server` | The HTTPS address of the REST server. |
| `repository` | The path of the repository on the server. The first segment is the account. With only one segment, the repository is at the path of the account itself. |
| `accountPasswordItem`, `repositoryPasswordItem` | The names of the vault items with the passwords, never the passwords. |
| `dormantReason` | Instead of the other properties: why the machine makes no backup. It is reported as dormant and not checked. |
| `blockedBy` | Optional, only with `dormantReason`: what must happen before the machine makes a backup. |

`dormantReason` and `blockedBy` are printed only with `--verbose`. A message about an invalid inventory never quotes it, also not the name of a machine.

| | Encrypted | Plain |
| --- | --- | --- |
| Declared with | `"inventory": "secrets/backups.sops.json"` and `ageIdentityFile` | `"inventory": "config/backups.json"` |
| File | A SOPS document, decrypted in memory, and only when its recipients are exactly those that `.config/sharedkernel-secrets.json` declares for its path. | A regular file of at most 1 MiB that is not reached through a link. |
| Needs | `sops` and an age identity file | nothing else |

**Whoever can read the repository can read a plain inventory**: the names of the machines, the address of the server, the accounts and repositories, the names of
the vault items, and which machines have no backup and why. Use an encrypted one when that must stay private. Passwords never belong in either of them, and the
format has no property for one.

The passwords are sent to the server that the inventory names. When it is not `fleet.server`, the whole check is refused before restic, the vault, or a credential file is
used, so a change to the inventory alone cannot send them to another server. This is required for an encrypted inventory too, because anyone can encrypt a changed one to the public
age recipients. The change can still choose which vault items are sent to the declared server,
and a change to both files can choose the server too, so review a change to either. Upper and lower case of the host name, the port 443, and a `/` at
the end make no difference.

### Scheduled task

The calls that open Windows files and read their access rules have tests that run only on Windows, and so do the calls that write the
credential file. The calls that create the files of the task and that use Task Scheduler have no automated test, and neither has a run of `credentials` with a real distribution.

The task runs every day at `startTime` local time, plus a random delay of at most `randomDelayMinutes`. It runs as the current account with its
highest rights and without a stored password, because restic needs administrator rights for a snapshot of the volume.

`source` marks the task. A task of the same name that has another mark, another account, another owner, or that starts another program is refused and
never changed. `directory` holds the worker, restic, and the settings of the job, each with its digest in the name.

`task apply` does this:

- It installs only files that have the declared digests, and a worker only when it is the published native program.
- It accepts only a `directory` on a fixed local drive, not on a removable or network one.
- It creates `directory` so that only administrators can change it, and refuses one that another account can change, move, or
  replace. `C:\Program Files` fits; a new directory directly below `C:\` usually does not. The directory above it must exist.
- It refuses a link, such as a junction, at every level of the path and in place of an installed file, because its owner decides where
  it leads.
- It reads the task again before it installs files and before it registers, and stops when the task changed.
- It registers the task so that the account can only read and start it, reads it back, and fails unless it is as declared.

`excludeCloudFiles` set to `true` leaves out files that are only online, such as those of OneDrive Files On-Demand. A snapshot of the volume
cannot download them, so without it each of them is an error.

Each run writes `reports/last-run.json` in `directory`: `result` (`complete`, `incomplete`, `failed`, or `refused`), `exitCode`, `message`,
`started`, `finished`, `snapshot`, the number of `errors`, their `kinds`, and the first `paths`. A run that restic started also leaves the error
output of restic in a `backup-*.log` there, and the last `keptLogs` logs (default: 14, from 1 to 1000) are kept. Only the administrators, the system, and the account of the task can
read these files. [`wsl health`](../SharedKernel.Workstation.Tool/README.md) can check the report.

The arguments of the task name the settings file and its digest, so a change to the repository has no effect until the next `task apply`. `--restic`,
and `--worker` with `workerSha256`, are needed only while the declared version is not installed. A new version of the tool can bring another worker, so run `task apply` after each update.

At each run the worker checks its own path, the settings, and restic in the same way before it starts anything, and keeps restic open while it runs.
`root` must be on a fixed local drive too. The [exit code of the worker](../SharedKernel.Backups.Worker/README.md) is the last run result of the task.
restic gets the directories of Windows from Windows and not from variables of the account, a `temp` directory in `directory` for its temporary files, and a
`cache` directory beside it for its cache. Only administrators and the system have access to both, because a cache in the profile could be changed without administrator rights.
The cache holds the directories of the snapshots, so a run asks the server only for what the cache lacks. The first run fills it and takes longer. You can delete the content of `cache` while no backup runs. It creates the repository only when the server says
that there is none. The credential file is always left out of the backup. A backup that restic ends with diagnostics counts as incomplete, because
restic reports a failed snapshot of the volume only that way.

### Credentials from a vault

`credentials plan` compares `windowsTask.credentialFile` with the passwords of `windowsTask.vault` and prints whether and why it must be written. `credentials apply` writes it when it
differs. Run both as the account of the task. The address and the account always come from `windowsTask`, so a changed vault cannot send the passwords to another server.

Unlock the vault in the distribution first; the tool never asks for a password. It starts `wsl.exe` in the system directory of Windows, never through `PATH`, with
`--distribution NAME --exec`, the vault program through `/usr/bin/env`, and at most one minute for each call. No shell takes part, `WSLENV` is removed, so it hands no Windows variable to the vault program, and the `PATH` of that program holds only its own directory and
`/usr/local/bin`, `/usr/bin`, and `/bin`. The program must
have the commands `unlocked`, whose exit code is 0 only for an unlocked vault, and `get --field FIELD -- ITEM`, as rbw has them. A program that is not installed looks the same as a locked vault. The
default user of the distribution must not be root.

A run is refused with exit code 2, and the file stays as it is, when:

- the distribution does not start, or the vault is locked or lacks an item or a field.
- a password has more than 8192 characters, a space, a quote, a backslash, or another character than printable ASCII, or the scheduled task would refuse the content.
- a part of the path is a link or another reparse point, or the file is not on a fixed local drive with access rules, such as NTFS.
- the directory above that of the file does not exist. The directory of the file itself is created, and only the account has access to it.
- another run writes the file at the same time.

The file must be written when it is missing, the task would refuse it, it has another password, or another account owns it or has access to it. The new content goes to a
temporary file beside it, `.restic.env.backups-pending` for `restic.env`, which belongs to the account and gives access to nobody else from its creation on. It is written to the disk and then takes the
place of the file, so an interrupted run leaves the previous file. The next `credentials apply` removes such a temporary file, but only when it still belongs to the account alone. `.restic.env.backups-lock` keeps a second run out; it is empty
and stays.

With a `vault`, the scheduled backup leaves out both files as it does the credential file. That is part of the settings of the task, so **run `task apply` after you add or remove `vault`**, and before the first
`credentials apply`. No message holds a password, the name of an item, or the output of the vault program.

## Safety

- restic and the vault of the fleet get a cleared environment. That vault gets only `HOME`, a fixed `PATH`, and `XDG_RUNTIME_DIR`; other variables that would
  move its configuration have no effect. `XDG_RUNTIME_DIR` is left out unless it is the absolute path of a directory, not a link, that belongs
  to the account and has mode 0700. Passwords reach restic only through it, never through an argument or a message.
- `status` and `restore-proof` pass `--no-lock` and `--no-cache` and write nothing to a repository.
- On Linux the private copy of restic is written only below a `TMPDIR` in which no other account can replace files.
- `restore-proof` restores into a new directory that only the account can read, below `TMPDIR`, and removes it also after a failure or a
  cancellation, unless [an option keeps it](#usage). It refuses a `TMPDIR` below the home directory or one in which another account can replace files.
- The bytes of a private key are cleared in memory after its check.

## Limits

- `catalog check` finds a needed vault only by the words of `vaultTerms`, and it trusts the list of `installed`; it asks no package manager.
- `catalog check` compares only declarations. `restore-proof` is the check of the real backup. The check cannot see:
    - a link or a mount point inside a root. restic stores a link and not its target, and with `--one-file-system` it skips other file systems.
    - a directory with a `CACHEDIR.TAG` file, which the Windows backup leaves out, and a Linux backup with `--exclude-caches`.
    - other excludes that the Linux backup gets, such as `--exclude` or a second `--exclude-file`, and whether it gets `excludeFile` at all.
    - the value of `HOME` in the process of the Linux backup. restic replaces `$HOME` with it, so it must be `sources[].home`.
    - a single name on disk that has composed and decomposed characters together, or marks in an order that is not canonical. The check compares each name only
      as it is written, fully composed, and fully decomposed, because the number of other spellings is too large to try. For such a name it can report a `backup`
      entry as covered that an exclude leaves out, and an `excluded` entry as left out that is in the backup.
- `status` trusts the list of snapshots. Only `restore-proof` reads data, and only of the declared files. Neither replaces `restic check`.
- Only the REST server of restic over HTTPS is supported.
- `restore-proof` of the backup of a Windows machine runs on Linux too; `task` does not install or update restic for other programs.
- The tool does not create the credential files of `sources`, prune snapshots, restore a machine, or remove a task or old files of `directory`.
- A process that is stopped with `SIGKILL` leaves the restore directory behind.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.Backups.Tool`. Command: `backups`. Source is public; registry publication remains deferred.
