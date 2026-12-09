# Site AppHost

Install the packed `PandaBear.SharedKernel.SiteAppHost` preview as a .NET template. Configure NuGet to resolve `PandaBear.SharedKernel.*` from the directory containing the matching previews. The generated entry point calls the packaged AppHost. The standard .NET SDK project pins `Aspire.Hosting.AppHost` and uses the paired Aspire CLI bundle for its platform's development control plane. Install that bundle with `dnx --yes aspire.cli@17.0.1 -- setup --install-path ~/.aspire`.

```sh
dotnet new install /path/to/preview/PandaBear.SharedKernel.SiteAppHost.<version>.nupkg
dotnet new site-apphost --output my-site-host
dotnet restore my-site-host/Site.AppHost.csproj
```

With Aspire CLI 17.0.1, set `site` to an absolute path to the inventory YAML. The following commands select the host from the alpha example and use its configured ports. Supply an ephemeral database password to the local AppHost through the process environment or another AppHost configuration provider under `Parameters:alpha-db-password`.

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

Every entry also declares its `type`. A Forgejo entry can enable Git over SSH with `ssh: {network: alpha-net, host: git.alpha.example, port: 6122}`. Aspire publishes that network's selected host address and port to container port 2222. The `host` field inside `ssh` is the advertised clone hostname. HTTP maps to container port 3000. Set `externalUrl` to the public base URL that Forgejo advertises for HTTP clones and links, for example `https://git.alpha.example/`. This can include a reverse-proxy path prefix. The HTTP listener continues to use `httpNetwork` and `httpPort`. Both Compose services use `restart: unless-stopped` to recover after a host restart. Compose waits for the database health check before starting Forgejo, which has its own HTTP readiness check.

## Credential binding

`passwordSecret` is a validated SOPS file and selector, for example `passwords.sops.yaml#alpha`. The file path must appear in the site's `secrets` declarations. `passwordParameter` names a secret Aspire parameter, for example `alpha-db-password`. Both consumers in the generated `docker-compose.yaml` refer to `${ALPHA_DB_PASSWORD}` through their respective `POSTGRES_PASSWORD` and `FORGEJO__database__PASSWD` settings. The publisher generates a companion `.env` with an empty password slot. Use the same reviewed YAML to look up `PostgresService.ComposePasswordVariable` for each database.

At apply time the guest provisioner resolves the selector relative to the site using its explicit SOPS identity and supplies the value through the Compose child process environment. Keep the generated password slot empty and credential values out of command arguments, output and persisted deployment files. The disposable AppHost accepts a separate ephemeral credential through `Parameters__alpha-db-password`.

## First owner

Forgejo starts with installation locked and public registration disabled. From a trusted operator session on the Compose host, select the deployed project, Compose file and Forgejo service ID. Check the existing administrators before commissioning the first account.

```sh
docker compose --project-name "$project" -f "$compose_file" exec -T "$service" forgejo admin user list --admin
```

When the administrator table contains only its heading, create the owner once. Set `owner_credential_file` to a new file within the operator's private directory, and `owner_login` and `owner_email` to the intended account. Forgejo generates the password in the container. The shell refuses to overwrite an existing regular file and restricts access to the operator. Run this command from a single commissioning session.

```sh
(
    umask 077
    set -C
    docker compose --project-name "$project" -f "$compose_file" exec -T "$service" \
        forgejo admin user create --admin --username "$owner_login" --email "$owner_email" \
        --random-password --random-password-length 40 --must-change-password=true > "$owner_credential_file"
)
```

Use the captured password for the owner's first sign-in and replace it when prompted. On a retry, check the administrator table again. If the owner exists, use the existing credential or the instance's account recovery procedure. A forced first password change also blocks token-authenticated API access until the owner completes the sign-in. Routine deployment and restart operate independently of this commissioning step.

After sign-in, read the owner account and a private repository through the protected API. Supply the HTTPS base URL in `external_url` and a private repository created under the owner in `repository`. Curl prompts for the rotated password. Check `login` and `is_admin` in the first response, then `private` and `clone_url` in the second.

```sh
curl --fail --user "$owner_login" "${external_url%/}/api/v1/user"
curl --fail --user "$owner_login" "${external_url%/}/api/v1/repos/$owner_login/$repository"
```

## Telemetry storage

The `victoriametrics` and `victorialogs` service declarations select the single-node vendor images. Both retain data in the site’s `storageRoot` and use the declared retention period. Set `httpNetwork` and `httpPort` together to publish a listener on the selected host address. Omit them to keep the service on the Compose network. See the [synthetic telemetry site](../../../samples/homelab/apphost/telemetry.yaml).

VictoriaMetrics accepts Prometheus and OpenTelemetry samples. Its container checks the native HTTP health endpoint. VictoriaLogs applies the byte limit and the journal stream fields declared by the site. Its secret Aspire parameter supplies HTTP basic authentication. Configure `systemd-journal-upload` with the base URL `/insert/journald`. A raw HTTP client posts journal export data to `/insert/journald/upload`. Readers query `/select/logsql/query`. Aspire checks `/health` over HTTP. The pinned VictoriaLogs image contains only the service executable, so its Compose deployment needs an HTTP probe from outside the container. [VictoriaLogs journald ingestion](https://docs.victoriametrics.com/victorialogs/data-ingestion/journald/)

The AppHost configures both images through Aspire’s container API. The evaluated VictoriaLogs provider, `YMJake.Aspire.Hosting.VictoriaLogs` 0.1.0-alpha.1, published under Aspire 17.0.1. Its NuGet metadata supplied no licensing terms or source repository URL, and it generated a different data mount. The AppHost keeps the digest pins, native arguments, restart policy and site-owned bind mounts explicit. [Provider metadata](https://www.nuget.org/packages/YMJake.Aspire.Hosting.VictoriaLogs/0.1.0-alpha.1)

### Prometheus scraping

An optional `scrape` mapping on a VictoriaMetrics service declares a native Prometheus configuration, its file-discovery inputs and its credential selectors. Paths are relative to the site YAML. Each file carries its own SHA-256 digest. The publisher verifies the same bytes it renders, writes the reviewed files beside the Compose manifest under `site-config/<digest>/`, and mounts the configuration file and discovery directory read-only at `/etc/prometheus/scrape.yml` and `/etc/victoriametrics/targets`. The site’s authentication substitutions resolve through secret Aspire parameters.

```yaml
scrape:
  config:
    path: monitoring/scrape.yml
    sha256: <SHA-256 of scrape.yml>
  targets:
    - path: monitoring/targets/applications.yml
      sha256: <SHA-256 of applications.yml>
  credentials:
    - variable: EXPORTER_TOKEN
      parameter: exporter-token
      secret: monitoring.sops.yaml#token
```

In this example the native scrape configuration uses `%{EXPORTER_TOKEN}` in its authorization credentials. VictoriaMetrics rereads its main configuration every minute and file-discovery targets every 15 seconds. Change the site’s digest and republish to deploy revised files.
