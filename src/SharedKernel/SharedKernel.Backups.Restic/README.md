# PandaBear.SharedKernel.Backups.Restic

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Checks restic backups that a repository declares in `.config/sharedkernel-backups.json`: the age of the latest snapshot, a restore of
declared files, and the scheduled backup task of Windows. `dotnet backups` runs it; the
[tool README](../../../tools/SharedKernel.Backups.Tool/README.md) describes the format, the exit codes, and the limits. Targets .NET 11.

| Type | Does |
| --- | --- |
| `BackupsConfiguration` | reads and validates the declaration |
| `BackupVerifier` | checks snapshots and restores proofs, for this machine and for a fleet; Linux only |
| `WindowsBackupTask` | compares or registers the scheduled task and its installed files; Windows only |
| `WindowsBackupWorker` | is the program that the task runs |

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

An expected failure of one source or machine becomes a `Refused` finding, so it does not hide the others. No finding and no exception message
holds a password, the content of a file, or the output of restic or the vault.

The library uses source-generated JSON and no reflection, so it supports trimming and NativeAOT.
