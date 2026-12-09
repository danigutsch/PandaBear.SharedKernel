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

A telemetry service can also declare `externalNetworks: [ingress]` to join an existing user-defined Docker bridge. The published project adds only the selected services to that bridge. The guest verifies bridge availability before apply and checks actual membership afterwards. For a disposable local run, resources share Aspire’s isolated network.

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
  usernames: {EXPORTER_USER: monitor}
  credentials:
    - variable: EXPORTER_TOKEN
      parameter: exporter-token
      secret: monitoring.sops.yaml#token
```

A public `basic_auth.username` can reference `%{EXPORTER_USER}`. Passwords and bearer tokens use encrypted selectors. In this example the native scrape configuration uses `%{EXPORTER_TOKEN}` in its authorization credentials. VictoriaMetrics rereads its main configuration every minute and file-discovery targets every 15 seconds. Change the site’s digest and republish to deploy revised files.

## Append-only restic repositories

A `rest-server` declaration places the pinned rest-server 0.14.0 container on a host. Set `storageRoot` to the persistent repository directory mounted at `/data`. Each account declares a lowercase `username`, a unique secret Aspire parameter in `hashParameter`, and an encrypted bcrypt verifier in `hashSecret`. The selector must point into a declared SOPS file. The publisher orders accounts by username and writes Compose parameter references. For example, `hashParameter: archivist-verifier` produces `${ARCHIVIST_VERIFIER}`. [Synthetic site](../../../samples/homelab/apphost/rest-server.yaml)

The AppHost uses Aspire 17’s container and parameter APIs to configure the upstream image. The integration gallery listed no restic hosting provider when this resource was selected. [Aspire integration gallery](https://aspire.dev/integrations/gallery/) · [rest-server 0.14.0](https://github.com/restic/rest-server/blob/v0.14.0/README.md)

The native server starts with `--private-repos --append-only`. It reads its account file from a mode-0600 file on the container’s memory filesystem. Docker administrators can inspect the verifier parameters in the container configuration. The client retains its HTTP password and its independent repository encryption password. Set `httpNetwork` and `httpPort` together to expose the HTTP listener on a selected host address. Omit both to keep traffic on the Compose network. Terminate HTTPS at the site’s trusted gateway before sending Basic credentials across an untrusted network. Anonymous requests return HTTP 401.

On a client, select a repository beneath that client’s own username and supply credentials through its private environment or credential manager. Set `RESTIC_REST_USERNAME` and `RESTIC_REST_PASSWORD` for HTTP authentication. Set `RESTIC_PASSWORD_FILE` to the private file containing the repository encryption password. A client with valid HTTP credentials can append backups. The server rejects deletion of existing snapshots through that endpoint. Inspect a known snapshot and restore into a fresh directory to establish what is recoverable.

```sh
export RESTIC_REPOSITORY="rest:https://backup.example.net/$RESTIC_REST_USERNAME/workstation/"
restic snapshots --json
restic check --read-data
restic restore "$snapshot_id" --target "$new_empty_directory"
sha256sum "$new_empty_directory/$known_file"
```

Compare the digest with a receipt retained independently of the server. Select the historical snapshot by its full ID when newer backups exist. The Linux container uses the declared bind mount. The macOS provider still requires a separate native check that its removable repository volume is mounted before its service starts.

## Authentik identity provider

An `authentik` declaration places the pinned 2026.8.5 server and its background worker on the host of a dedicated PostgreSQL 18 service. Both writers use the same persistent `data`, `templates` and read-only `certs` directories under `storageRoot`. Prepare the application directories for the image UID 1000 and the PostgreSQL directory for UID 999 in the daemon’s user namespace. Only the server publishes port 9000 on the selected host address. Both processes run the upstream `ak healthcheck`. The external HTTPS origin identifies the site’s issuer. A loopback HTTP origin is supported for a local rehearsal. [Synthetic site](../../../samples/homelab/apphost/authentik.yaml)

The site supplies native blueprint files, each with a site-relative path and SHA-256. The AppHost reads those exact bytes and attaches them read-only to both writers. Keep site policy in the blueprint and refer to credentials using its `!Env` tags. Declare each authorized `AK_` variable with its own secret Aspire parameter and SOPS selector. The sample uses separate session-signing, operator-password, operator-token and relying-party credentials. The blueprint initializes the local operator and confidential client. The worker needs access to its database and blueprint files. The Compose container receives no Docker socket. [Sample native blueprint](../../../samples/homelab/apphost/authentik/lab-identity.yaml) · [Upstream blueprint lifecycle](https://docs.goauthentik.io/customize/blueprints/)

Run the read-only verification against the selected origin after publishing and starting the service. It verifies the authenticated local superuser, each declared issuer and the actual authorization-code response for each registered client. It rejects OAuth errors in the query and fragment, a changed endpoint and a redirect outside the intended origin or registered client. The CLI disables redirects on credential-bearing requests.

```sh
inventory identity verify --site "$site" --service "$service" --age-identity "$identity_file"
```

For standby Compose, declare `standby: {systemIdentifier: '...'}` using the independently recorded PostgreSQL cluster identifier. Supply an already seeded PostgreSQL 18 physical replica with its `standby.signal`. The database starts without an application profile after validating that replica. The server, worker and compatibility Valkey run under the explicit `app` profile. A switch requires independently fencing the old writers, promoting the correct replica and verifying that both replacement writers finish their work. Update the site's active-role declaration before a promoted database needs to restart. The TrueNAS catalog app, external ingress, offline MFA material and physical switch still require their platform-specific operator procedures.

The Aspire integration gallery listed no Authentik hosting integration when this resource was selected. The AppHost uses Aspire's native container, PostgreSQL, parameter and Compose APIs. [Aspire integration gallery](https://aspire.dev/integrations/gallery/) · [Authentik 2026.8 release contract](https://docs.goauthentik.io/releases/2026.8/)

## Syncthing peers

The two hosts in `samples/homelab/apphost/syncthing.yaml` each select the pinned upstream Syncthing 2.1.7 image. Each `peers` entry supplies a certificate-derived device ID and a static TCP address. A folder uses the same logical ID on all participating peers and lists the devices allowed to receive its contents. Its local directory name can differ on every host. The Compose publisher binds the transfer port to the selected host address. The authenticated control API listens on loopback inside the container. Global and local discovery, relays, automatic port forwarding and usage reporting are disabled. The Aspire catalog has no Syncthing integration, so the AppHost uses Aspire's native container resource. [Aspire integrations](https://aspire.dev/integrations/gallery/) · [Syncthing configuration](https://docs.syncthing.net/users/config.html)

Generate one native identity per peer with `syncthing generate --home=<private-directory>` and read its pin with `syncthing device-id --home=<private-directory>`. Store the base64 encoding of each complete PEM file (`cert.pem` and `key.pem`) in separate fields in the site's encrypted file, then use the corresponding secret selectors and unique Aspire parameter names in the site. Replace the sample identities, recipient and addresses with the owner's values. Keep each private key within its intended site's custody. The example contains encrypted, synthetic material. The integration test generates fresh identities for every run. [Syncthing device IDs](https://docs.syncthing.net/dev/device-ids.html)

Prepare `storageRoot` for UID and GID 1000 on each Linux host. The database lives under `state` and each folder has a directory under `files`. The process checks its certificate and private key against the selected device ID before opening persistent storage. The container's private memory-backed filesystem holds native identity material and a fresh control API credential. Filesystem ownership and preexisting folders survive container replacement. Set each folder’s optional `mode` to `sendreceive` (the default), `sendonly` or `receiveonly`. The local folder’s direction is independent of its remote peers.

Run the publisher, credential checks and native two-way transfer with the repository's integration test and a Docker-compatible Linux engine with Compose available. To exercise a locally installed preview, set `SITE_TEST_PACKED_APPHOST` to the built DLL of an AppHost generated from the matching packed template.

```sh
dotnet test --project tests/SharedKernel.SiteAppHost.Tests.Integration -c Release
```

## Paperless document archive

A `paperless` service publishes Paperless-ngx 3.4.2 with a dedicated PostgreSQL 17.11 database and Redis 8.10.3 broker. Both dependencies listen inside the project. `httpNetwork` and `httpPort` select the archive's published address. `externalUrl` supplies its browser origin. Declare a local break-glass owner, database password and signing key as separate encrypted selectors. The optional `oidcProviders` selector contains the site's native allauth OpenID Connect provider JSON, including its confidential client secret. The AppHost renders secret parameter names. [Example site](../../../samples/homelab/apphost/paperless.yaml) · [Paperless authentication configuration](https://docs.paperless-ngx.com/configuration/#authentication)

`storageRoot` holds the local `data`, `postgres` and `redis` directories. Search and classifier files need local filesystem locking. `libraryRoot` contains `media`, `consume` and `export`. Mount the intended library first, create `.paperless-library` on that filesystem, then record its SHA-256 as `libraryMarkerSha256`. Persistent runs and published containers verify this read-only marker before starting Paperless. The example uses the exact bytes `lab-grove document library` followed by a newline. Prepare the writable directories for the container users or their rootless namespace mappings. The example's `consumer` sets polling, stability delay, worker count and threads per worker. Allow incoming files enough time to finish writing and bound OCR concurrency to the host's available resources. Additional OCR languages outside the pinned image's bundled set require its package source during initialization.

An operator retains one original document's ID, byte count and SHA-256 independently of the archive. The synthetic example includes the exact 68-byte original for its receipt. Ingest it as the first document in a clean installation, grant a dedicated reader access to that document and store its native Paperless API token at `readback.tokenSecret`. `inventory documents verify` first checks the endpoint's anonymous challenge, then streams the authenticated original and verifies its size and digest. [Example original](../../../samples/homelab/apphost/paperless/receipt.txt) · [Paperless REST API](https://docs.paperless-ngx.com/api/)

```sh
inventory documents verify --site site.yaml --service archive --age-identity /private/operator.age
```

### Native export and recovery

Use `document_exporter` with the separately held `exportPassphraseSecret` when recording a native backup. The passphrase protects sensitive fields such as mail credentials. Original documents and other exported data still require protected backup storage. Keep the passphrase version associated with each snapshot. Run the exporter against a readable, non-empty source and use a fresh destination when taking an independent snapshot. Retain the source document-record count and SHA-256 values of `manifest.json` and `metadata.json` separately from that destination. [Paperless export and import](https://docs.paperless-ngx.com/administration/#document-exporter)

Recover the complete export into a quiescent, operator-controlled directory and compare it with those source receipts. `verify-export` checks the native version and encryption metadata, counts unique document records, verifies original and OCR archive bytes, and matches the site's independent document receipt. The supported format is the native, monolithic 3.4.2 manifest with the originals included.

```sh
inventory documents verify-export --site site.yaml --service archive --directory /private/recovered-export \
  --manifest-sha256 "$SOURCE_MANIFEST_SHA256" --metadata-sha256 "$SOURCE_METADATA_SHA256" --expected-count "$SOURCE_DOCUMENT_COUNT"
```

Run `document_importer` with the snapshot's passphrase on a separate, empty installation of the same version. The native exporter omits API tokens. Issue a new target reader token, store it under that site's independently declared selector and run `inventory documents verify` against its own origin. Restore qualification includes recovered metadata, OCR text, protected originals, and a second read after restart. Site-specific taxonomy, mailbox automation, scanner ACLs, macOS mount ownership and off-site backup custody follow their respective site procedures.

## Retained Syncthing writer

Select `type: syncthing-retained` to publish an existing Linux UID/GID 1000 writer. Set `storageRoot` to the existing native root containing `config/config.xml`, `cert.pem` and `key.pem` beside that XML, and `config/index-v2/main.db`. Set `contentRoot` to the separate original host tree and `contentTarget` to its original container mount path. The folders use their original IDs, subdirectory names, modes and remote device IDs. Each directory must still contain its `.stfolder` marker.

Supply the original `deviceId`, `syncNetwork`, `syncPort`, `gui: {network, port}` and `guiUser`. Under `reviewedConfig`, supply `path` and `sha256` for an exact private copy of the quiesced XML. Store this copy under the site directory with operator-only access and exclude it from version control. It contains the native API credential and GUI password verifier. The publisher checks the SHA-256, native configuration version, static GUI credentials, listening protocols, folder membership, paths and modes. The published Compose document contains the digest. The certificate and private key stay in their native host directory.

Publish with the normal `--site` and `--site-host` options. The `app` Compose profile exposes the authenticated HTTP GUI on its selected address and the transfer port on TCP and UDP. The fixed startup guard verifies the native XML, original device key pair, initialized database and preexisting folders before starting the process. Review and republish changes to the native XML before restarting the writer. Once the operator's separate switch procedure has confirmed the source writer is stopped and the retained trees are current, activate the profile from the approved Compose project with `docker compose --profile app up -d`. The ordinary guest deployment and Aspire run commands refuse a retained writer. Appliance catalog ownership and switch-generation authority remain with the site's incumbent procedure. [Syncthing GUI configuration](https://docs.syncthing.net/users/config) · [Native REST interface](https://docs.syncthing.net/dev/rest.html)

Run the native acceptance suite from the repository root with a local Docker Engine and Compose, or set `ASPIRE_CONTAINER_RUNTIME=podman` for a compatible rootless installation. The fixture creates a separate project, enrolls disposable peers, confirms delivery from a QUIC-only sender, replaces the retained container, then checks the original device, GUI access, folder direction and file bytes. Set `SITE_TEST_PACKED_APPHOST` to an installed consumer's absolute `Site.AppHost.dll` path to exercise that package through the same fixture.

```sh
dotnet test --project tests/SharedKernel.SiteAppHost.Tests.Integration/SharedKernel.SiteAppHost.Tests.Integration.csproj -c Release
```
