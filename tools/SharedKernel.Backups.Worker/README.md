# SharedKernel.Backups.Worker

The program of the scheduled backup task that `dotnet backups task apply` registers on Windows. It runs one restic backup of one directory with a
snapshot of the volume. It is not a package: publish it from this repository on Windows x64 and declare the SHA-256 of the result.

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
| 2 | The backup was refused or failed. Nothing was backed up. |
| 3 | The backup is incomplete, or restic reported diagnostics, for example that it could not make the snapshot of the volume. |

See the [backups tool](../SharedKernel.Backups.Tool/README.md) for the declaration, the checks, and the limits.
