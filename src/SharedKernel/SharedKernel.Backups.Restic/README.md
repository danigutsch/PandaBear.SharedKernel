# PandaBear.SharedKernel.Backups.Restic

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Checks restic backups that a repository declares in `.config/sharedkernel-backups.json`: the age of the latest snapshot, a restore of
declared files, and the scheduled backup task of Windows with its credential file. It also compares a catalog of what a new machine needs,
`.config/sharedkernel-backup-catalog.json`, with the declared backups. `dotnet backups` runs it; the
[tool README](../../../tools/SharedKernel.Backups.Tool/README.md) describes the format, the exit codes, and the limits. Targets .NET 11.

| Type | Does |
| --- | --- |
| `BackupsConfiguration` | reads and validates the declaration |
| `BackupCatalog` | reads and validates the catalog, finds where it disagrees with the declared backups, and adds a private inventory of installed applications, of which no message has more than a position; it checks that each application has an entry, or a reason to have none, for every platform of its packages, and that the vault can be opened without the vault |
| `BackupVerifier` | checks snapshots and restores proofs, for this machine and for a fleet; Linux only |
| `BackupCheckOptions` | chooses whether findings have details, and whether the fleet may use the vault |
| `WindowsBackupTask` | compares or registers the scheduled task and its installed files; Windows only |
| `WindowsBackupCredentials` | compares the credential file of the task with a vault in a WSL distribution, or writes it; Windows only |
| `WindowsBackupWorker` | is the program that the task runs |

## Windows

The calls that open Windows files and read their access rules have tests that run only on Windows, and so do the calls that write the
credential file. The calls that create the files of the task and that use Task Scheduler have no automated test.

## Example

```csharp
var configuration = await BackupsConfiguration.Read(root, cancellationToken);
var verifier = new BackupVerifier(root, configuration, new BackupHost
{
    Home = home,
    Runner = new BoundedProcessRunner(TimeSpan.FromMinutes(30)),
    Sops = () => ProcessSopsTool.Find(new SystemToolRunner(), PathExecutableResolver.Default),
});
foreach (var finding in await verifier.CheckSources(cancellationToken))
{
    Console.WriteLine($"{finding.Verdict} {finding.Name} {finding.Message}");
}
```

The check of the catalog with a private inventory such as `{ "version": 1, "installed": { "android": ["https://apps.example.invalid/notes"] } }` in a stream:

```csharp
var catalog = await BackupCatalog.Read(root, cancellationToken);
catalog = await catalog.AddInventory(inventory, cancellationToken);
foreach (var finding in await catalog.Check(root, configuration, cancellationToken))
{
    Console.WriteLine($"{finding.Verdict} {finding.Name} {finding.Message}");
}
```

`ProveSource` and `ProveMachine` restore the declared files into a new private directory and remove it. With a `RestoreOutput` the files stay in a target or in the temporary
directory, and `OnKept` gets its path before the restore starts. A directory that is kept holds restored secrets, and the caller deletes it. `BackupHost.TemporaryDirectory`
is the directory for temporary files, that of the process by default.

`CheckFleet` and `ProveMachine` read the machines from an encrypted or a plain inventory. `FleetDeclaration.Server` pins the server of both. `CheckFleet` uses the credential
file of this machine with the same repository, else the first one of its account, and else the vault. `ProveMachine` uses only the vault. `BackupCheckOptions` limits both to the credential files, or fills
`BackupFinding.Details`. The details hold paths from the server, so escape them before they are written to a terminal, for example with
`ControlCharacters.Escape`.

An expected failure of one source or machine becomes a `Refused` finding, so it does not hide the others. No finding and no exception message
holds a password, the content of a file, or the output of restic or the vault, except for the paths of a snapshot in the details.

`BackupsConfiguration.ResolveWindowsTask` returns the Windows task with the profile folder in place of a leading `~`. `WindowsBackupTask.Run` and
`WindowsBackupCredentials.Run` refuse a declaration that still has one. The latter needs a runner with a time limit, because a WSL distribution can fail to start:

```csharp
var findings = await WindowsBackupCredentials.Run(
    configuration.ResolveWindowsTask(home), apply: false, new BoundedProcessRunner(TimeSpan.FromMinutes(1)), cancellationToken);
```

The library uses source-generated JSON and no reflection, so it supports trimming and NativeAOT.
