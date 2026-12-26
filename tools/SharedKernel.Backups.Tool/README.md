# PandaBear.SharedKernel.Backups.Tool

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Checks the [restic](https://restic.net/) backups that a repository declares in `.config/sharedkernel-backups.json`. `status` reports whether the
latest snapshots are recent enough, `restore-proof` restores declared files and compares them, and `task` installs a scheduled backup on Windows.

## Prerequisites

| Command | Needs |
| --- | --- |
| `status`, `restore-proof` | Linux and a restic program with the declared SHA-256 |
| the same with `--fleet` | also `sops`, an age identity file, and an unlocked vault program |
| `task plan` | Windows x64 with Windows PowerShell |
| `task apply` | the same in an elevated terminal, a published [worker](../SharedKernel.Backups.Worker/README.md), and a restic program |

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
dotnet backups restore-proof home
dotnet backups restore-proof home --snapshot 0000000000000000000000000000000000000000000000000000000000000000
dotnet backups restore-proof desktop --fleet --root ../machine-config
dotnet backups task plan
dotnet backups task apply --worker SharedKernel.Backups.Worker.exe --restic restic.exe
dotnet backups --help
```

Each line of the output has a verdict, a name, and an explanation.

| Exit code | Meaning |
| --- | --- |
| 0 | Every backup is current, every file is as declared, or the task is as declared. |
| 1 | A backup is stale or missing, a restored file is missing or differs, or `task plan` found a difference. Also a command line that does not parse. |
| 2 | The command was refused, failed, or was canceled, so the state is not known. |

The worst finding decides the exit code.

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
      "proofs": [
        { "path": "notes/kept.txt" },
        { "path": "notes/fixed.txt", "sha256": "0000000000000000000000000000000000000000000000000000000000000000" }
      ]
    }
  ],
  "fleet": {
    "inventory": "secrets/backups.sops.json",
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
    "workerSha256": "0000000000000000000000000000000000000000000000000000000000000000",
    "resticSha256": "0000000000000000000000000000000000000000000000000000000000000000",
    "repository": "https://backup.example.invalid/desktop/files",
    "account": "desktop",
    "credentialFile": "C:\\Users\\example\\AppData\\Local\\restic\\restic.env",
    "root": "C:\\Users\\example",
    "excludes": ["*.vhdx", ".ssh", ".gnupg"],
    "startTime": "12:00",
    "randomDelayMinutes": 60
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
| `proofs[].path` | A file below the root that must be in the snapshot. |
| `proofs[].sha256` | The digest that the restored file must have. |
| `proofs[].syncthingDevice` | Instead of a digest: the Syncthing device ID that the restored certificate must have. |
| `fleet.inventory` | The encrypted inventory, see below. |
| `fleet.ageIdentityFile` | The file with the age identity that decrypts the inventory. |
| `fleet.vault.program` | The absolute path of the vault program. A bare name is an error, because the `PATH` of the caller would choose the program. It is called with `unlocked`, and with `get --field FIELD -- ITEM`. |
| `fleet.vault.*Field` | The fields with the password of the account and of the repository, `password` without a value. |
| `fleet.proofs[]` | The files that `restore-proof --fleet` compares for a machine, and the root of its backup. |

### Credential file

It holds `NAME=value` lines. `RESTIC_REPOSITORY` and `RESTIC_PASSWORD` are required, `RESTIC_REST_USERNAME` and `RESTIC_REST_PASSWORD` are optional,
and any other variable is an error. The repository is `rest:` and an HTTPS address without user information. On Linux the file must belong to the
account and have mode 0600. On Windows it must belong to the account and give access to no other account, also not to administrators.

### Fleet inventory

The file is a SOPS document. It is decrypted in memory, and only when its recipients are exactly those that `.config/sharedkernel-secrets.json`
declares for its path. The decrypted JSON:

```text
{
  "version": 1,
  "server": "https://backup.example.invalid/",
  "machines": {
    "desktop": { "repository": "desktop/files", "accountPasswordItem": "desktop account", "repositoryPasswordItem": "desktop repository" },
    "spare": { "dormantReason": "stored in a cupboard" }
  }
}
```

The first segment of `repository` is the account. A machine with a `dormantReason` is reported as dormant and
not checked; the reason is never printed.

### Scheduled task

The calls that open Windows files and read their access rules have tests that run only on Windows, and those tests are not part of the
continuous integration of this repository. The calls that create protected files and that use Task Scheduler have no automated test.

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

The arguments of the task name the settings file and its digest, so a change to the repository has no effect until the next `task apply`. `--worker`
and `--restic` are needed only while the declared version is not installed.

At each run the worker checks its own path, the settings, and restic in the same way before it starts anything, and keeps restic open while it runs.
`root` must be on a fixed local drive too. The [exit code of the worker](../SharedKernel.Backups.Worker/README.md) is the last run result of the task.
restic gets the directories of Windows from Windows and not from variables of the account, a `temp` directory in `directory` for its temporary files, which
only administrators and the system can read,
and `--no-cache`, because a cache in the profile could be changed without administrator rights. It therefore reads more from the server at each run. It creates the repository only when the server says
that there is none. The credential file is always left out of the backup. A backup that restic ends with diagnostics counts as incomplete, because
restic reports a failed snapshot of the volume only that way.

## Safety

- restic and the vault get a cleared environment. The vault gets only `HOME`, a fixed `PATH`, and `XDG_RUNTIME_DIR`; other variables that would
  move its configuration have no effect. `XDG_RUNTIME_DIR` is left out unless it is the absolute path of a directory, not a link, that belongs
  to the account and has mode 0700. Passwords reach restic only through it, never through an argument or a message.
- `status` and `restore-proof` pass `--no-lock` and `--no-cache` and write nothing to a repository.
- On Linux the private copy of restic is written only below a `TMPDIR` in which no other account can replace files.
- `restore-proof` restores into a new directory that only the account can read, below `TMPDIR`, and removes it also after a failure or a
  cancellation. It refuses a `TMPDIR` below the home directory or one in which another account can replace files.

## Limits

- `status` trusts the list of snapshots. Only `restore-proof` reads data, and only of the declared files. Neither replaces `restic check`.
- Only the REST server of restic over HTTPS is supported.
- `restore-proof` of the backup of a Windows machine runs on Linux too; `task` does not install or update restic for other programs.
- The tool does not create credential files, prune snapshots, restore a machine, or remove a task or old files of `directory`.
- A process that is stopped with `SIGKILL` leaves the restore directory behind.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.Backups.Tool`. Command: `backups`. Source is public; registry publication remains deferred.
