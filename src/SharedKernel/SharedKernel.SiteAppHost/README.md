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

VictoriaMetrics accepts Prometheus and OpenTelemetry samples. Its container checks the native HTTP health endpoint. VictoriaLogs applies the byte limit and the journal stream fields declared by the site. Its secret Aspire parameter supplies HTTP basic authentication. Journald senders use `/insert/journald`, and readers query `/select/logsql/query`. Aspire checks `/health` over HTTP. The pinned VictoriaLogs image contains only the service executable, so its Compose deployment needs an HTTP probe from outside the container. [VictoriaLogs journald ingestion](https://docs.victoriametrics.com/victorialogs/data-ingestion/journald/)

The AppHost configures both images through Aspire’s container API. The evaluated VictoriaLogs provider, `YMJake.Aspire.Hosting.VictoriaLogs` 0.1.0-alpha.1, published under Aspire 17.0.1. Its NuGet metadata supplied no licensing terms or source repository URL, and it generated a different data mount. The AppHost keeps the digest pins, native arguments, restart policy and site-owned bind mounts explicit. [Provider metadata](https://www.nuget.org/packages/YMJake.Aspire.Hosting.VictoriaLogs/0.1.0-alpha.1)

## Syncthing peers

The two hosts in `samples/homelab/apphost/syncthing.yaml` each select the pinned upstream Syncthing 2.1.7 image. Each `peers` entry supplies a certificate-derived device ID and a static TCP address. A folder uses the same logical ID on all participating peers and lists the devices allowed to receive its contents. Its local directory name can differ on every host. The Compose publisher binds the transfer port to the selected host address. The authenticated control API listens on loopback inside the container. Global and local discovery, relays, automatic port forwarding and usage reporting are disabled. The Aspire catalog has no Syncthing integration, so the AppHost uses Aspire's native container resource. [Aspire integrations](https://aspire.dev/integrations/gallery/) · [Syncthing configuration](https://docs.syncthing.net/users/config.html)

Generate one native identity per peer with `syncthing generate --home=<private-directory>` and read its pin with `syncthing device-id --home=<private-directory>`. Store the base64 encoding of each complete PEM file (`cert.pem` and `key.pem`) in separate fields in the site's encrypted file, then use the corresponding secret selectors and unique Aspire parameter names in the site. Replace the sample identities, recipient and addresses with the owner's values. Keep each private key within its intended site's custody. The example contains encrypted, synthetic material. The integration test generates fresh identities for every run. [Syncthing device IDs](https://docs.syncthing.net/dev/device-ids.html)

Prepare `storageRoot` for UID and GID 1000 on each Linux host. The database lives under `state` and each folder has a directory under `files`. The process checks its certificate and private key against the selected device ID before opening persistent storage. The container's private memory-backed filesystem holds native identity material and a fresh control API credential. Filesystem ownership and preexisting folders survive container replacement. The site publisher covers Linux TCP peers. TrueNAS catalog ownership, standby profiles, QUIC/UDP listeners and restoration of appliance-managed identities require their respective deployment and recovery providers.

Run the publisher, credential checks and native two-way transfer with the repository's integration test and a Docker-compatible Linux engine with Compose available. To exercise a locally installed preview, set `SITE_TEST_PACKED_APPHOST` to the built DLL of an AppHost generated from the matching packed template.

```sh
dotnet test --project tests/SharedKernel.SiteAppHost.Tests.Integration -c Release
```
