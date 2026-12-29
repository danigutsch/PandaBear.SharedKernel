# PandaBear.SharedKernel.Backups.Restic

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Checks restic backups that a repository declares in `.config/sharedkernel-backups.json`: the age of the latest snapshot, a restore of
declared files, and the scheduled backup task of Windows. It also compares a catalog of what a new machine needs,
`.config/sharedkernel-backup-catalog.json`, with the declared backups. `dotnet backups` runs it; the
[tool README](../../../tools/SharedKernel.Backups.Tool/README.md) describes the format, the exit codes, and the limits. Targets .NET 11.

| Type | Does |
| --- | --- |
| `BackupsConfiguration` | reads and validates the declaration |
| `BackupCatalog` | reads and validates the catalog, and finds where it disagrees with the declared backups |
| `BackupVerifier` | checks snapshots and restores proofs, for this machine and for a fleet; Linux only |
| `WindowsBackupTask` | compares or registers the scheduled task and its installed files; Windows only |
| `WindowsBackupWorker` | is the program that the task runs |

## Windows

The calls that open Windows files and read their access rules have tests that run only on Windows, and those tests are not part of the
continuous integration of this repository. The calls that create protected files and that use Task Scheduler have no automated test.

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

`ProveSource` and `ProveMachine` restore the declared files into a new private directory and remove it. With a `RestoreOutput` the files stay in a target or in the temporary
directory, and `OnKept` gets its path before the restore starts. A directory that is kept holds restored secrets, and the caller deletes it. `BackupHost.TemporaryDirectory`
is the directory for temporary files, that of the process by default.

An expected failure of one source or machine becomes a `Refused` finding, so it does not hide the others. No finding and no exception message
holds a password, the content of a file, or the output of restic or the vault.

The library uses source-generated JSON and no reflection, so it supports trimming and NativeAOT.
