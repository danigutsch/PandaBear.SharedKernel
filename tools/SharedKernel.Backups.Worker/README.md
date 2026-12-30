# SharedKernel.Backups.Worker

The program of the scheduled backup task that `dotnet backups task apply` registers on Windows. It runs one restic backup of one directory with a
snapshot of the volume. The package of the [backups tool](../SharedKernel.Backups.Tool/README.md) brings it along, so a consumer builds and declares nothing.

The calls that open Windows files and read their access rules have tests that run only on Windows. The calls that create protected files and that use Task Scheduler have no automated test.

To use your own build instead, publish it on Windows x64, declare the digest as `workerSha256`, and pass the file with `--worker`. Two builds of the same revision have different digests.

```powershell
dotnet publish tools/SharedKernel.Backups.Worker -c Release -p:PublishProfile=Native -o artifacts/backup-worker
Get-FileHash artifacts/backup-worker/SharedKernel.Backups.Worker.exe -Algorithm SHA256
```

Only a NativeAOT build runs, because it is one file that one digest covers. `--identity` prints the text by which `task apply` recognizes the program.

The task passes the only other command line, `run --settings PATH --sha256 DIGEST`. The settings file holds the declaration as it was at the last
`task apply`; the worker reads no repository and no user configuration.

| Exit code | Meaning |
| --- | --- |
| 0 | The backup is complete. |
| 1 | The backup failed: restic could not open or create the repository, did not start, or did not end as expected. Do not count on a snapshot. |
| 2 | The worker refused to start restic, because of its arguments, its rights, or a file that is not trusted. Nothing was backed up. |
| 3 | The backup is incomplete, or restic reported diagnostics, for example that it could not make the snapshot of the volume. |

See the [backups tool](../SharedKernel.Backups.Tool/README.md) for the declaration, the checks, and the limits.
