# Site AppHost

Install the packed `PandaBear.SharedKernel.SiteAppHost` preview as a .NET template. Configure NuGet to resolve `PandaBear.SharedKernel.*` from the directory containing the matching previews. The generated entry point calls the packaged AppHost. Its SDK resolves Aspire's development control plane for the local platform.

```sh
dotnet new install /path/to/preview/PandaBear.SharedKernel.SiteAppHost.<version>.nupkg
dotnet new site-apphost --output my-site-host
dotnet restore my-site-host/Site.AppHost.csproj
```

With Aspire CLI 13.6.5, set `site` to an absolute path to the inventory YAML. The following commands select the host from the alpha example and use its configured ports. Supply an ephemeral database password to the local AppHost through the process environment or another AppHost configuration provider under `Parameters:alpha-db-password`.

```sh
aspire publish --apphost my-site-host/Site.AppHost.csproj --output-path artifacts/alpha --non-interactive -- --site "$site" --site-host lab-beryl
aspire run --apphost my-site-host/Site.AppHost.csproj --detach --non-interactive -- --site "$site" --site-host lab-beryl
curl --fail http://localhost:6181/api/v1/version
aspire stop --apphost my-site-host/Site.AppHost.csproj --non-interactive
```

The default local run uses disposable container storage and local endpoints. For persistent local runs prepare each storage directory for its container's UID and pass `--disposable false`. Compose publication always uses the declared paths and binds the network addresses of the selected host.

| Service | Required site fields | Result |
| --- | --- | --- |
| `postgres` | `id`, `host`, `storageRoot`, `databaseName`, `passwordParameter`, `passwordSecret` | A digest-pinned PostgreSQL 18 server on the Compose network. The data root mounts at `/var/lib/postgresql`. |
| `forgejo` | `id`, `host`, `storageRoot`, `database`, `httpNetwork`, `httpPort` | A digest-pinned rootless Forgejo server. The database ID identifies a dedicated PostgreSQL service on the same host. The `data` and `config` children of the storage root mount at `/var/lib/gitea` and `/etc/gitea`. |

Every entry also declares its `type`. A Forgejo entry can enable Git over SSH with `ssh: {network: alpha-net, host: git.alpha.example, port: 6122}`. Aspire publishes that network's selected host address and port to container port 2222. The `host` field inside `ssh` is the advertised clone hostname. HTTP maps to container port 3000. Compose waits for the database health check before starting Forgejo, which has its own HTTP readiness check.

## Credential binding

`passwordSecret` is a validated SOPS file and selector, for example `passwords.sops.yaml#alpha`. The file path must appear in the site's `secrets` declarations. `passwordParameter` names a secret Aspire parameter, for example `alpha-db-password`. Both consumers in the generated `docker-compose.yaml` refer to `${ALPHA_DB_PASSWORD}` through their respective `POSTGRES_PASSWORD` and `FORGEJO__database__PASSWD` settings. The publisher generates a companion `.env` with an empty password slot. Use the same reviewed YAML to look up `PostgresService.ComposePasswordVariable` for each database.

At apply time the guest provisioner resolves the selector relative to the site using its explicit SOPS identity and supplies the value through the Compose child process environment. Keep the generated password slot empty and credential values out of command arguments, output and persisted deployment files. The disposable AppHost accepts a separate ephemeral credential through `Parameters__alpha-db-password`.
