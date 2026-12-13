# Service recovery tool

Run `service-recovery` on a trusted controller with Docker Compose and age installed. Supply the site YAML, the exact Compose artifact published for its host and the stable project name used to deploy it. A native Docker context can select a remote daemon. Its connection and SSH trust belong to the controller.

## Custody and protected readback

Declare a recovery policy on the Forgejo service. The named recipient group supplies the public age recipients. The repository and relative path select a private Git file that the archive and restored service must return.

```yaml
backup:
  recipientGroup: recovery-operators
  repository: example-owner/protected
  path: README.md
  tokenSecret: secrets/api.sops.yaml#recoveryRead
```

Every command reads the read-only Forgejo API token as the credential `SERVICE_RECOVERY_TOKEN`, the same way the inventory tool reads its credentials: the environment variable of that name when it is set, otherwise the source that the `--credentials` document maps it to. Use a token scoped to repository reads.

```sh
service-recovery backup ... --credentials /site/credentials.yaml --credentials-identity /custody/site.agekey
```

```yaml
version: 1
credentials:
  SERVICE_RECOVERY_TOKEN:
    secret: secrets/api.sops.yaml#recoveryRead
```

The document's directory is the site store, and `--credentials-identity` is the age identity that decrypts its files; the inventory tool's README describes the document in full. A credentials document that cannot be read stops the command with `The credentials document cannot be read or is invalid.`, and a mapped value that cannot be taken from the store stops it with `REFUSING: <reason>`, before any runtime is contacted. The database password stays in the provisioned PostgreSQL container. Decryption uses a separate operator-held age identity. Keep the controller's per-user application data directory on encrypted storage with capacity for the database dump, repository and configuration trees.

## Capture and fence

```sh
service-recovery backup --site alpha.yaml --host node-a --service forge \
  --project alpha --context alpha --compose alpha/docker-compose.yaml \
  --archive /archives/alpha-online.age
```

Backup authenticates to the private repository, stops Forgejo, takes a PostgreSQL custom-format dump and captures both Forgejo directories including the signing configuration. It publishes the encrypted file and starts the source again. Choose a new archive path for each capture.

For a transfer of service, run the same command with `fence` and a new final archive path. The source remains stopped with database connections disabled. PostgreSQL records the digest of the final ciphertext. A repeat with the same final archive verifies the fence.

## Restore and verify

Provision the target PostgreSQL cluster with its own database credentials. Create the target Forgejo container from its reviewed Compose artifact and leave it stopped. Both Forgejo bind directories must exist and be empty. Use distinct source and target projects and clusters.

```sh
service-recovery restore --site bravo.yaml --host node-b --service forge \
  --project bravo --context bravo --compose bravo/docker-compose.yaml \
  --source-site alpha.yaml --source-host node-a --source-service forge \
  --source-project alpha --source-context alpha --source-compose alpha/docker-compose.yaml \
  --archive /archives/alpha-final.age --identity /custody/archive.agekey

service-recovery verify --site bravo.yaml --host node-b --service forge \
  --project bravo --context bravo --compose bravo/docker-compose.yaml \
  --archive /archives/alpha-final.age --identity /custody/archive.agekey
```

Restore requires access to the original database's maintenance catalog to check that the source is fenced against this archive. It stages the database, repository and configuration before starting the target and reading back the private Git object and its SHA-256 content digest. The target retains the original database under a unique rollback name recorded in its maintenance catalog. A second restore of a verified archive checks the target receipt and the protected file. The separate `verify` command decrypts the archive and repeats the readback.

After a controller interruption, repeat the same operation on the same controller with the same archive path. The source journal identifies its partial native dump and capture helper. The target journal identifies staged directories, database names and the restore receipt. The next operation clears its previous plaintext directory under the controller’s per-user application data. A forced shutdown can leave plaintext there until the next attempt. Restrict access to this directory and the Docker daemon throughout recovery.

An offline loss of the source requires an operator-custody procedure with independent evidence that the old writer cannot return.

## Exit codes

The codes mean the same in every tool (`ToolExitCodes` in SharedKernel.Processes).

| Code | Meaning |
| --- | --- |
| 0 | The operation completed, including its protected readback. |
| 1 | The recovery operation stopped: a guard refused the source or target, a native step failed, or the readback differs. The message names the reason. Also an invalid command line and a canceled command. |
| 2 | The operation has no result: the selected deployment, a credential, the identity or a file is invalid, missing or cannot be read. |
