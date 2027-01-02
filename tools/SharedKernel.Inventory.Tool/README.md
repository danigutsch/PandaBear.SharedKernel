# Infrastructure inventory CLI

Validate a versioned site file and generate an Ansible inventory for review. The file declares hosts, networks, roles and hardware facts. See the [synthetic site](https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/samples/homelab/site.yaml) for a complete example.

Install the candidate with the repository SDK. Configure the local candidate feed in NuGet.Config and substitute its version for VERSION.

```sh
dotnet new tool-manifest
dotnet tool install PandaBear.SharedKernel.Inventory.Tool --version VERSION
dotnet tool run inventory -- validate --site site.yaml
dotnet tool run inventory -- check-secrets --site site.yaml
dotnet tool run inventory -- render --site site.yaml --connection-network management
dotnet tool run inventory -- list-documents --site site.yaml
dotnet tool run inventory -- render --site site.yaml --document group_vars/forge/service.yaml
dotnet tool run inventory -- render --site site.yaml --document .chezmoidata/service.yaml
```

The commands accept UTF-8 YAML up to 1 MiB and exit 0 on success. A validation, parsing or file error writes a diagnostic to standard error and exits 2. Successful validation is silent. Rendering writes the complete inventory to standard output. It includes private host aliases and, when a connection network is selected, addresses. Use a private destination for real inventories.

The renderer uses aliases for Ansible connections by default. With `--connection-network`, every host must have exactly one address on the named network. Rendering checks this requirement before it writes any output.

`check-secrets` resolves encrypted file paths relative to the directory containing the site YAML. Run it in a checkout under your control. It checks SOPS metadata against the group's declared public recipients. Shared files require two distinct administrator recipients. It exits 1 if a file is missing or cannot be read, a path follows a symbolic link, or its key holders differ from the declaration.

Use `--document` to render one of the private YAML mappings declared under `variableDocuments`. Each key is the destination relative to the consumer's inventory or chezmoi source. The tool writes to standard output. Run it from a private workspace when the site contains real data.

## Exit codes

Every command uses the same codes (`ToolExitCodes` in SharedKernel.Processes):

| Code | Meaning |
| --- | --- |
| 0 | The command did what was asked, and everything it checked holds. `plan` exits 0 whatever it lists, unless its section says otherwise. |
| 1 | The answer is no: the target differs from the declaration, also after an `apply`, or a check failed. Also an invalid command line, an interrupted command and an unexpected error. |
| 2 | There is no answer. Either the request was refused (an invalid declaration or input, a missing credential or program, an account with the wrong name or rights, a guard), or the target did not answer or gave an answer that the command does not understand. After an `apply`, code 2 alone does not say whether something changed; the message does. |

A command that checks several things prints one line for each: `OK` on standard output, and on standard error `FAIL` for a wrong answer or `UNPROVEN` for a missing one. It runs every check and exits with the highest code, so exit 1 means that everything could be judged.

## Site declarations

A command that reads the inventory site file, such as `validate`, `check-secrets`, `render` and `list-documents`, accepts up to 1 MiB, as above, and fails a larger one with `The site file exceeds the 1 MiB limit.` Every other `--site` declaration is read the same way: UTF-8 YAML of at most 256 KiB, a leading byte order mark ignored, roster templates expanded, an untagged root mapping with exactly the keys the command knows, and `version: 1`. A larger file fails with `The declaration is larger than 256 KiB.`, invalid UTF-8 with `The declaration is not valid UTF-8.`, and another version with `Only version 1 is supported.` The credentials document is read the same way with a limit of 64 KiB, without templates. Files that a declaration references and observations that the operator supplies have their own limits, named with each command.

Every command that speaks HTTP to a service it operates or observes uses one direct transport: it follows no redirect, keeps no cookie, ignores any proxy setting of the environment and checks certificate revocation. Each answer is read only up to the bound that its command names. The heartbeat and the endpoint link checks build their own transport, because they connect to a declared address or validate against declared authorities.

## Credentials, rosters and minted values from the site's encrypted store

Every command that reads a credential names it in its declaration as an environment variable (`tokenRef`, `passwordRef`, `--token-env` and the like). Two options of the whole command tree let a site keep those values, and the lists that repeat people, in its encrypted store instead of in a wrapper. The service recovery tool takes the same two options from the same library, `SharedKernel.Custody`:

```sh
inventory <any command> --credentials credentials.yml --credentials-identity /abs/path/to/identity.txt ...
```

The directory of `credentials.yml` is the site store: every encrypted file, roster and `--store` target is a path below it, never above it and never through a link. `--credentials-identity` is the age identity file that decrypts the store, as `--age-identity` is for the commands that deploy services and verify their readback; it is read only when a value is actually needed. The identity is passed to sops only as the path in `SOPS_AGE_KEY_FILE`, the one way every library operation uses it, and sops is found on the path.

```yaml
version: 1
credentials:                              # optional: a document without it only fixes the store directory
  FORGE_TOKEN:                            # the name a declaration references
    secret: secrets/forge.sops.yaml#forge.token
  FORGE_TOKEN_PREVIOUS:
    secret: secrets/forge.sops.yaml#forge.token
    revision: HEAD                        # the copy of that file in this revision, for a rotation's previous value
    optional: true                        # an absent source is skipped
  ADMIN_PASSWORD:
    env: SOME_OTHER_VARIABLE              # another environment variable (the default for a name that is not listed)
```

A name that is already set in the environment keeps that value, so an operator can override any entry. A name that the document does not list is read from the environment. An entry whose name ends with `*` covers every name with that prefix, such as one password per person: `HA_PERSON_*: {secret: users.sops.yaml#password_{name}, optional: true}` makes `HA_PERSON_alice` read `password_alice` (the rest of the name may hold letters, digits, `_` and `-` only; the longest prefix wins). A listed name is resolved only when a command asks for it, once per run, so a command decrypts nothing it does not reference. A source that holds no value (no such file, no such key, no such file in that revision, an empty value) is skipped when it is `optional` and otherwise stops the command with `REFUSING: Credential NAME has no value in its source.`; a file that exists but cannot be decrypted, a revision that git does not know, a missing identity or a value with a NUL character stops the command even when the source is optional. The messages name the credential and never a value, a key or a directory. Decrypted values live in the process only: they are never put on an argument list, in output, in an exception or in a temporary file (a revision's ciphertext is copied to a private temporary directory, which is removed, because sops reads a file).

### Recipient policy

`policy: <site declaration>` in the credentials document names a site declaration (relative to the document, inside the store) with the `recipientGroups` and `secrets` that `check-secrets` and the protected commands enforce. When it is named, every encrypted file that the credentials path decrypts, rosters included, or writes with `--store` must be declared there, and the age recipients in its sops metadata must be exactly the declared group. The check runs before any decryption, on the copy at a revision as well as on the working tree, before the preflight of a store and again on the new ciphertext before it replaces the file. A file that is not declared, whose metadata cannot be read or whose recipients differ stops the command with `REFUSING:` and a fixed message. Without `policy` the credentials path trusts the files it is pointed at.

### Lists from a roster

Anywhere a declaration expects a list, a mapping with the single key `each` produces that list from rows of the store: the people of a group, the accounts that have a per-service flag, the devices and the topics each may read.

```yaml
members:
  each:
    from:
      secret: people.sops.yaml#people     # an encrypted list of mappings; or  file: devices.yaml#ntfy_devices  for a plain file
    where:                                # optional; a mapping holds when every entry does, a sequence of mappings when one does
      authentik_groups: family            # a list field holds a value when one item equals it; also {contains: x}, {in: [a, b]}, {not: x}
    with:                                 # optional: bind the one row of another source that a condition finds, as a field of this row
      owner:
        from: {secret: people.sops.yaml#people}
        where: {username: "{person}"}
    as:
      username: "{username}"
      displayName: "{display_name}"
      passwordRef: "{password_var|upper}"
      groups: "{authentik_groups}"        # a value that is exactly one placeholder keeps its type: a list stays a list
```

`where` entries may name a dotted field (`services.forgejo_ssh_keys`), and a missing part is simply absent, so a roster may omit an optional section; the matchers are a literal, `in`, `contains`, `not` and `present: true|false` (not null, not empty, not false). `as` is rendered once per row: `{field}` or `{outer.field}` take a value from the row, then from each enclosing row; `{field|upper}` upper-cases; `{{` and `}}` are literal braces; a nested `each` produces a nested list, whose `where` can compare with the enclosing row (`in: "{servers}"`) or with a value that `with` bound (`"{owner.authentik_groups}": {contains: admins}`). A reference to a field that no row has, a lookup that does not find exactly one row, an unknown matcher or a source that is not a list of mappings makes the declaration invalid, so a typo never yields an empty list. A source is read once per run, a roster has at most 10000 rows and a template nests at most four levels. The template is replaced by the list it produces before the command reads its declaration, so every other rule of the declaration still applies and the same declaration with the list written out is read identically. A mapping, such as a location that a local untracked file holds, is spliced with `include: {file: local.yml#location}` (or `secret:`); it is replaced by the value as written, decimals unquoted. Roster templates need `--credentials`, because its directory locates the roster; plain files are read only from below that directory, at most 1 MiB each.

### Keeping a minted value

`postgres tls mint` keeps the certificate and the private key as two keys of one encrypted file, set in one atomic replacement, with `--store-certificate <file>#<key> --store-key <file>#<key>` (both, the same file, different keys); `postgres tls verify --from-store-certificate ... --from-store-key ...` proves such a pair from the store without writing it to disk, and fails with `half-entered TLS pair` when one half is missing. The commands that mint a single secret (`technitium metrics-token mint`, `opencloud token mint`, `forgejo runners mint`) take, besides `--output`, `--store <file>#<key path>`: the key of an existing encrypted file below the store that receives the value. Give `--output`, `--store` or both. The command checks first that the file exists and decrypts with the identity, so nothing is minted that cannot be kept. The value is set with `sops set --value-stdin` on a private copy, so every other value, the data key and the recipients stay; the new version replaces the file only while the file still holds the bytes that were read, is flushed to disk, and is read back and compared before the command reports success. A file that changed meanwhile, a failed set or a value that does not read back fails the command (the minting commands discard what they minted exactly as they do when an `--output` cannot be written). Only ciphertext is written. Needs sops 3.11.0 or newer, the first release whose `set` accepts `--value-stdin` (sops 3.11.0 release notes); an older or unidentifiable sops is refused before anything is set.

```sh
inventory technitium metrics-token mint --site metrics.yml --store <file>#<key> --credentials <store>/credentials.yml --credentials-identity <identity>
inventory forgejo runners mint --site forgejo.yml --owner <org> --name <runner> --store <file>#<key> --credentials ... --credentials-identity ...
inventory postgres tls mint --site postgres-tls.yml --store-certificate <file>#<cert key> --store-key <file>#<key key> --credentials ... --credentials-identity ...
inventory postgres tls verify --site postgres-tls.yml --from-store-certificate <file>#<cert key> --from-store-key <file>#<key key> --credentials ... --credentials-identity ...
```

Records that a site keeps next to its secrets, such as when a secret was last rotated or the identifier that a runner mint prints, stay the site's own.

## Provision an Ubuntu service host

A host can declare management access alongside its addresses and hardware facts. The network selects exactly one controller-reachable address. Keep the independently recorded Ed25519 host entry in the site directory and supply the absolute SSH identity path through the declared environment variable.

```yaml
management:
  network: controller
  port: 22
  user: provisioner
  knownHostsFile: trust/node.host
  identityEnvironment: LAB_NODE_LOGIN
  project: lab-services
  stagingRoot: /home/provisioner/staging
  stateRoot: /var/lib/lab-deployment
```

The same commands apply after a blank-disk installation or when adopting an existing Ubuntu server. The selected login must have noninteractive sudo for package administration and Docker daemon queries.

```sh
dotnet tool run inventory -- host plan --site site.yaml --host node
dotnet tool run inventory -- host apply --site site.yaml --host node
dotnet tool run inventory -- host verify --site site.yaml --host node
```

Plan reads the package database. An empty plan produces no output. Apply installs the Docker runtime and Compose plugin, and reads back their state. Verify checks the pinned login, package database, server version and native Compose version independently. For a disconnected guest, pass both `--apt-lock` and `--guest-archive-directory` to apply. The authenticated lock resides on the controller and the matching archives reside on the guest.

## Deploy services to a managed Linux host

Publish the selected host's Aspire Compose document, review its image digests, exposed listeners, bind sources, database settings and secret references, and record its SHA-256 with that approval.

```sh
sha256sum -- site/compose/docker-compose.yaml
```

Set `APPROVED_SHA256` to that recorded digest. The artifact path is relative to the directory containing the site YAML. The selected management account needs its pinned host key, login identity and noninteractive sudo. The host runtime must already pass `inventory host verify`.

```sh
inventory services plan --site site/site.yaml --host forge-host --compose-file compose/docker-compose.yaml --sha256 "$APPROVED_SHA256"
inventory services apply --site site/site.yaml --host forge-host --compose-file compose/docker-compose.yaml --sha256 "$APPROVED_SHA256" --age-identity /private/site.agekey
inventory services verify --site site/site.yaml --host forge-host --compose-file compose/docker-compose.yaml --sha256 "$APPROVED_SHA256"
```

An empty plan indicates convergence. Verification checks container identity, image, mount sources, bound ports, restart policy, native health and the Forgejo version API. Apply claims the dedicated guest state and data roots, makes fresh rootless Forgejo data and configuration directories owned by UID and GID 1000, and serializes the Compose transaction with a guest kernel lock. A retry reuses the recorded ownership and exact approved artifact. Existing unclaimed data or a project owned by a different deployment blocks application.

A VictoriaMetrics service can declare an `observations` mapping from names to MetricsQL expressions. Use the site’s published HTTP listener to read them.

```sh
inventory metrics read --site samples/homelab/apphost/telemetry.yaml --service timeseries
```

Each JSON entry contains the value and the source sample’s Unix timestamp in seconds. Exit code 0 means every reading has one matching series. Exit code 2 means that a reading is missing; with JSON on standard output, each missing, ambiguous or non-finite reading is a `null` entry, and without it the site or a query failed. The caller decides how old a sample may be for its operation.

To assess health, declare `assessment.maxAgeSeconds`, `futureToleranceSeconds` and a `signals` mapping on the service. Each required name selects a declared observation. Its rule pairs a domain (`finite`, `nonnegative` or `binary`) with one comparison (`equal`, `below` or `atLeast`). The time bounds include both endpoints. In the sample site, a fresh queue depth of 12 is unhealthy.

```sh
inventory metrics assess --site samples/homelab/apphost/telemetry.yaml --service timeseries
```

The JSON report includes each required signal and the overall health. Exit code 0 means all required signals are healthy. Exit code 1 accompanies an unhealthy report. Exit code 2 means at least one required signal lacks timely, admissible evidence, or the site or a query failed with a diagnostic on standard error. A value outside its declared domain appears as `Invalid` in the signal report and makes the overall health `Unknown`.

Apply takes a local snapshot of the declared encrypted files, checks the complete recipient sets and decrypts the selected values with SOPS. The pinned SSH connection carries password bytes through standard input. A reopened descriptor in guest tmpfs supplies the dotenv data to Compose. Docker stores the resulting service environment in its daemon state. Restrict access to that daemon and its data.

Changing encrypted credential inputs on an initialized PostgreSQL volume requires the selected password to authenticate against the existing database before application. A separately managed database password rotation must finish before deploying the corresponding credential change. Removing a service or relocating its data requires an explicit migration. The plan reports extra project members for review.

Service deployment and recovery reserve the same Docker project and each existing PostgreSQL cluster before changing containers. A disabled database, an unfinished capture or restore, or a permanent recovery fence blocks deployment. Planning identifies the database whose recovery state needs attention. Resolve it through the recovery operation that owns it.

For a VictoriaMetrics placement, apply installs the approved scrape file and discovery files under the project's content-addressed `site-config` directory. Every generation contains a `targets` directory, including a site with no discovery files. The guest checks ownership, read-only file permissions, complete membership and every digest before Compose starts. A changed immutable file or an unexpected discovery file requires operator review.

Verification runs a PromQL query against VictoriaMetrics. VictoriaLogs must return its health body and refuse an anonymous LogSQL query. Explicit apply also reads the protected API with its declared credential over a private input pipe. An internal listener is checked in the inspected container network namespace using the guest's curl binary. The rest-server verifier checks its protected account file and native HTTP challenge.

A Syncthing peer claims a dedicated storage root for its database and synchronized folders. A fresh root is created with mode 0750 for UID and GID 1000. An existing unclaimed root must be empty and writable by that owner. Apply preserves its existing data and ownership. Each peer supplies separate SOPS references for its base64-encoded native certificate and private key.

Verification checks the running container user, writable bind, transfer socket and effective device identity, peer routes, folder access and private control settings. The GUI stays on container loopback. A remote peer can be offline during verification. A change to managed control settings produces a bounded repair of the affected local peer.

### Managed Paperless archives

Prepare the selected library on the guest before running the service plan. Its mounted root and the `.paperless-library` marker must be root-owned and protected against non-owner writes. Record the marker's SHA-256 in the site. Provide the existing `media`, `consume`, and `export` directories with read, write and search access for the container account (UID/GID 1000). The Linux provider checks these through the guest before starting or accepting any service. It leaves library ownership, ACLs and contents under site management. A missing mount, swapped marker or symlink requires operator correction.

The provider claims an empty local storage root and creates private index, PostgreSQL 17 and Redis directories. Keep native database/index state, deployment state, staging and the mounted library disjoint. PostgreSQL and Redis are private project members. An explicit application checks the initialized PostgreSQL role over TCP with both password controls and compares the existing application's signing, owner-bootstrap and OIDC values before accepting changed credentials. Rotate persistent credentials through the applicable native application procedure.

A fresh archive initially has no documents. After the first start, ingest the independently witnessed original or import the verified site export into the fresh installation. Repeat `inventory services apply`. The two-phase deployment remains pending until the guest's published socket challenges anonymous access and its native document record resolves to the retained length and SHA-256. `inventory services verify` and a subsequent empty plan repeat that observation. Run `inventory documents verify --site site.yaml --service archive --age-identity /private/operator.age` to verify the protected original through the external origin using the site's separate read token. A healthy login page alone cannot establish that the document library is available.

## Verify a monitoring pair

Declare the primary and standby Gatus and ntfy origins, the direct primary Gatus origin, the authorization endpoint, the managed topic and the response-header policy in a version 1 site file. The primary browser, standby browser, authorization and notification origins use HTTPS. The direct application origin supports HTTP and HTTPS.

```sh
inventory monitoring verify --site samples/homelab/apphost/monitoring.yaml --pair workshop --timeout 10
```

The operator makes nine anonymous application requests. It verifies the primary authorization redirect, primary and standby ntfy health, primary direct Gatus health and protected statuses, standby Gatus health and its protected browser response, and the refusal of a fixed canary notification on each declared topic. The standby browser challenge must carry each required error header and omit each forbidden header. An accepted canary reaches the managed topic and the command reports a failure.

Health checks follow up to ten same-origin redirects. The browser challenge, the status listing and the publication checks inspect the response from the declared endpoint. Each operation has its own deadline. A mismatch is a `FAIL` and an application that does not answer is `UNPROVEN`; the remaining checks still run.

### Push the recovery heartbeat

`inventory monitoring heartbeat --site heartbeat.yml --service <name> [--result success|failure]` pushes the recovery controller's liveness, or a result, to a Gatus external endpoint. Without `--result` it reports the controller heartbeat as a success on the endpoint `<group>_<service>-controller`; with it, the result goes to `<group>_<service>-result`.

```yaml
version: 1
endpoint: https://status.example.test
tokenRef: STATUS_PUSH_TOKEN
services: [vaultwarden, authentik]
group: recovery        # the Gatus endpoint group
address: 192.0.2.33    # optional: connect here instead of resolving the host
```

The token comes only from the environment variable `tokenRef` names, must be 32 to 256 characters of letters, digits and `._~+/=-`, and is sent only in the `Authorization` header of an empty POST. It is never printed and never part of a URL. A service that is not listed sends nothing. `address` dials that address while the certificate and SNI are still checked against the host, which binds the push to a surviving ingress without DNS. Redirects and proxies are never followed, and the request has a ten second deadline.

The output is one JSON line, `{"Ok":true,"ObservedAt":<unix seconds>}` or `{"Ok":false,"ObservedAt":...,"Error":"delivery_unproven"}`, and no raw error text is printed. The exit code reports delivery only: 0 when Gatus answered 2xx, 2 when delivery is not proven. A delivered `--result failure` therefore exits 0.

## Verify ntfy devices

`inventory ntfy devices verify --site ntfy.yml [--timeout 15]` proves, for every declared device and every server it reads from, that the device is its own ntfy user, that its credential authenticates as that user, and that it can read its alert topics. It also proves that anonymous visitors are refused on each of those topics and, when declared, that a drill reader can read its topic. The command is read-only: every request is a GET, and nothing is published. One private, versioned declaration names each password by environment variable and never holds it. The tool reads the whole declaration before it reads a password or sends a request, and no output contains a password.

```yaml
version: 1
servers:
  primary: https://ntfy.example
  standby: https://ntfy2.example      # optional
devices:
  - name: phone-one                   # the ntfy user name
    passwordRef: NTFY_PHONE_ONE_PASSWORD
    reads:
      - server: primary
        topic: alerts
      - server: standby
        topic: alerts
drill:                                # optional
  server: standby
  user: drill-reader
  passwordRef: NTFY_DRILL_PASSWORD
  topic: alerts
```

Every key is checked exactly. A server is an HTTPS origin; plain HTTP is accepted only for a loopback address. Device names are unique without regard to case, and each device lists each server and topic once.

For each server a device reads from, the tool reads `/v1/account` and requires the credential to authenticate as the declared user with the ordinary `user` role. That endpoint answers an anonymous caller with a 200, so a 200 alone proves nothing, and an `admin` bypasses the access list. Only then does it read `/<topic>/auth`, which authorizes a read and does nothing else, for each topic. A credential that fails the first read is not tried again, so one finding does not spend the server's authentication rate limit. The findings tell the causes apart:

- `401`: the user does not exist or the credential is rejected. ntfy answers both the same way, and a device that changed its own password lands here too.
- `403`: authenticated, but without a read grant on the topic.
- `429`: ntfy is rate-limiting authentication failures, so the answer is unknown (`UNPROVEN`), not healthy.
- No answer within the deadline, a failed connection and any other status are `UNPROVEN`. Redirects are never followed, so a credential is not forwarded.

A password variable that is not set is `UNPROVEN` for its device without a request, and the remaining devices still run. Each response is read within 64 KiB and each request has its own `--timeout` deadline. Output is one `OK` line per proven subject on standard output and one `FAIL` or `UNPROVEN` line per finding on standard error.

The command does not prove that a device cannot publish, and it does not enumerate undeclared users; both need the server's own CLI or an administrator credential. It does not read the server's databases.

### Minimum privilege

Each declared device signs in as a named ntfy user whose role is `user` and who holds only `read` access on its declared topics (with `auth-default-access` deny-all). `GET /v1/account` is answered for anonymous callers too, so the command compares the reported username with the declared name, and it refuses a device whose role is `admin`, because an ntfy admin reads and writes every topic and bypasses the access list. Source: <https://docs.ntfy.sh/config/> (roles, access control).

## Verify a restored ntfy auth database

`inventory ntfy restore verify --site ntfy.yml --database /srv/restore/auth.db --topic alerts [--server primary]` asserts that a restored ntfy auth database still authenticates the declared devices. It reads the same declaration as `ntfy devices verify`; the devices that read the topic on the server are the ones expected, so the two commands cannot disagree about who should be there. It reads no credential and sends no request.

The database is opened read-only and immutable with Microsoft.Data.Sqlite, so SQLite creates no `-wal` or `-shm` file beside it and never recovers a journal, and the tool never writes to the directory. Every statement is a fixed string; no table or column name comes from the file. The file must be a regular file of at most 256 MiB, and a link is refused. Password hashes are measured with `length()` in SQLite and never read, and the output names only declared devices and the topic.

It refuses to call a restore: an absent or zero-byte file (`restic restore --include` exits 0 having written nothing when the path or tag matches no snapshot); a file that SQLite cannot read or whose `PRAGMA integrity_check` is not `ok`; a database without the `user` and `user_access` tables; a declared device that is absent, tombstoned (`user.deleted` is set), or whose password hash is shorter than 20 characters; a device that is not an `admin` and has no read grant on the topic, because ntfy runs deny-all; and a non-empty `-wal` file beside the database, because the main file alone is then stale and may lack committed changes. Success prints `OK 2 device user(s) restored with a read grant on alerts: phone-one, tablet-one (4 user(s) in the database)`; every finding is a `FAIL` line on standard error and the exit code is 1. A declaration in which no device reads the topic is refused with exit 2, because the check would assert nothing.

## Verify a restored Jellyfin backup

`inventory jellyfin restore verify --directory /srv/restore/backups [--min-users 1] [--deployed-version 12.4.0]` opens the newest `.zip` below the restored directory, which is the archive that Jellyfin's own backup writes while it runs (a hot copy of its SQLite files can come back consistent but stale, and `integrity_check` reports that as `ok`). It reads no database; the archive holds one JSON array per table.

It refuses: an absent directory, a directory or `.zip` that is a link (never followed), or a directory without a `.zip`; an empty file or one that is not a zip; a member whose bytes do not match the CRC-32 and length that the archive records (the check that notices a truncated write); a manifest without a server version; an archive written by a newer server than `--deployed-version` (versions are compared padded, so `12.4.0.0` equals `12.4.0`); an archive written without the database; and fewer than `--min-users` accounts in `Database/Users.json`. Member names are matched without regard to case and with `\` read as `/`, and manifest keys are accepted in camelCase or PascalCase. Reads are bounded: 16 GiB per archive, 1,000,000 members, 64 GiB uncompressed in total, 16 MiB per JSON member. Success prints `OK 2 account(s) in jellyfin-backup-20260831024500.zip, written by Jellyfin 12.4.0.0 on 2026-08-31T02:45:00+02:00`; the output never contains a hash or a path.

## Smoke-test Radicale through its ingress

`inventory radicale smoke --site radicale-smoke.yml [--timeout 10]` proves from outside that people can use Radicale: an anonymous request for the shared collection is refused with 401, the well-known CalDAV address is Radicale's own redirect to `/`, and every declared account can PROPFIND its home, each declared collection, the linked shared collection and the shared collection itself, and read the planted canary event through its link (a PROPFIND alone cannot tell a dangling link from a resolved one). It sends only GET and PROPFIND, follows no redirect, retries nothing, and treats a missing answer as a failure.

```yaml
version: 1
origin: https://cal.example
shared: shared/family          # the shared collection, outside every home
link: family                   # its name inside every home
canary: restore-canary.ics     # the planted event
collections:                   # optional; rendered in every home
  - appointments
accounts:
  - user: alice
    passwordRef: RADICALE_ALICE_PASSWORD
```

The declaration is validated completely before a credential is read or a request is sent. Passwords come only from the named environment variables; a variable that is unset or a placeholder is reported as `UNPROVEN` for that account and nothing is sent for it. The anonymous probe is the first segment of `shared`, a collection path rather than `/`, because Radicale redirects the root to its web UI before any rights check.

### Minimum privilege

The smoke only reads: anonymous `GET` requests, and per account `PROPFIND` at depth 0 plus a `GET` of the canary. Each declared account needs read access only: rights `R` on its principal collection and `r` on its calendar and link collections and on the shared collection (<https://radicale.org/v3/> rights, "Permissions from the first matching section are used. If no section matches, access gets denied."). Radicale has no endpoint that reports an account's rights, so the tool cannot refuse an over-privileged account; use the `from_file` rights backend and grant the smoke accounts no `W` or `w`.

## Verify an offline Syncthing restore

Run `inventory syncthing verify-restore --config-dir /private/restored-config --expect-device-id "$known_device" --expect-folder photos --expect-folder archive` on the host that holds the quiesced restored directory. Obtain the device ID and folder expectations independently from the paired peers or retained site declarations. The device ID is given in Syncthing's native form, eight dash-separated groups of seven upper-case characters; any other spelling is refused before anything is read. Each expected folder can identify a native folder by ID, label or path. The command checks that `cert.pem` matches `key.pem`, that the certificate derives the expected Syncthing ID, and that `config.xml` registers the device and contains every expected folder. On success it prints the total number of native folders as JSON, for example `{"folders":3}`. A device ID in another spelling exits 2. A failed verification, which includes a missing or unreadable file, exits 1 and omits the identity, filenames and folder names from the diagnostic.

For a Linux x64 restore host without a managed runtime, build the standalone operator from a reviewed checkout with `dotnet publish tools/SharedKernel.Inventory.Tool/SharedKernel.Inventory.Tool.csproj -c Release -r linux-x64 -p:PublishProfile=Native`. Keep the executable on the host that owns the restored tree. The verifier reads PEM files up to 64 KiB each and native XML up to 1 MiB from physical directory and file paths.

### Inspect a VictoriaMetrics store

`metrics query`, `range`, `names`, `labels`, `series` and `cardinality` inspect
the published listener of a declared VictoriaMetrics service. With multiple
stores, select one with `--service`. Place `--json` and `--timeout` after the
operation name. An instant query uses the store's default lookback unless
`--step` supplies an explicit window.

```sh
inventory metrics names --site samples/homelab/apphost/telemetry.yaml --contains queue --json
inventory metrics range 'queue_items' --site samples/homelab/apphost/telemetry.yaml --start -6h --step 1m
inventory metrics cardinality --site samples/homelab/apphost/telemetry.yaml --top 10 --label job
inventory metrics rules --site samples/homelab/apphost/telemetry.yaml --name Queue
inventory metrics dashboards --site samples/homelab/dashboards/site.yaml
```

Run `inventory metrics archives --site samples/homelab/archive-health/site.yaml` to check a scheduled collection or manual export. Each archive source declares its native age and item-count queries, a query lookback, and its maximum age. An optional third query measures how much later an unfinished attempt began. The roster references a versioned YAML enablement flag or a collection of named members with individual flags. The example uses a two-day check for each enabled nightly archive and a separate 45-day check for a monthly export.

The command returns 0 when all enabled archives have fresh, nonempty readback. A stale, missing, empty or interrupted archive returns 1. An unreadable roster, an unavailable store or ambiguous, invalid or non-finite readback returns 2. Disabled sources produce no requests.

`metrics dashboards` reads each provisioned Grafana JSON file under the declared
`dashboards.directory`. It evaluates each target against the site's VictoriaMetrics
store with the board's lookback and the reviewed scraper's interval. Declare
temporarily empty targets under `emptyUntilPopulated` and event-only targets
under `quietWhenHealthy`. Each entry names its board, title, original expression
and reason. A temporarily empty target returning data prompts removal of its
exception. Exit 1 reports a failed target or exception. Exit 2 reports an
invalid declaration or missing evidence from the store.

`metrics alerts` reads remote-written `ALERTS` and, for the human-readable
report, independently queries `rules.evaluatorQuery` before explaining each
alert from the mounted YAML. `metrics rules` reads `rules.directory` beneath
the site file's directory or an explicit `--root` and can run offline. `--name`
filters both rule output formats. Both a refused query (`REJECTED`)
and an unavailable store or unreadable native result (`UNPROVEN`) exit 2.

## Check a site's secrets without a key

None of these commands decrypts anything, reads a key or prints a value. They name files and, where relevant, public keys only. Site policy is declared in a versioned YAML file (`--site`), never hard-coded. Recipient checks against the creation rules are already covered by `dotnet secrets verify` (policy in `.config/sharedkernel-secrets.json`), so this tool adds no second recipient check.

### Verify that stores are still encrypted

`inventory secrets files verify --site secrets.yml` finds every file under the declared roots that ends in a declared suffix and asks `sops filestatus` (found on `PATH`) whether it is encrypted. It exits 0 only when every store is proven encrypted. A store that is plaintext is a `FAIL` (exit 1). A store that sops cannot read, an answer that is not exactly `{"encrypted":true|false}`, a missing `sops`, an unreadable directory, a symbolic-link root and a declaration that finds no store are `UNPROVEN` (exit 2): a check that cannot ask never answers encrypted. Output is `OK <path>`, `FAIL <path>: <reason>` or `UNPROVEN <path>: <reason>`, never any sops output.

```yaml
version: 1
files:
  suffixes: [.sops.yml, .sops.json]   # required
  roots: [secrets, ansible]           # optional, default "."
  optionalRoots: [local]              # optional: absent is fine, present is searched
  skip: [node_modules]                # optional directory names
  exclude: [secrets/README.sops.yml]  # optional exact paths
  inputType: yaml                     # optional: yaml, json, dotenv, ini or binary
```

sops 3.9.0 or later is needed for `filestatus`. The tool never runs `sops --version`, which makes a network call, and strips key and forge environment variables from the child process.

### Render a registry reference

`inventory secrets doc generate|verify --site secrets.yml` renders tables from a registry of names and metadata into the region of a document between two declared marker lines. `generate` replaces only that region, atomically. `verify` writes nothing and exits 1 when the region differs from a fresh rendering. The columns, conditions, counts and wording are declared; the registry holds names and metadata, never values.

```yaml
version: 1
document:
  registry: registry.yml          # relative to this file
  target: docs/runbook.md
  begin: "<!-- BEGIN GENERATED registry -->"
  end: "<!-- END GENERATED registry -->"
  empty: "-"                      # optional cell text for a missing value
  preamble: ["_Rendered from the registry._", ""]   # optional lines
  tables:
    - list: stored                # the registry list rendered here
      heading: "### Stored secrets"
      conditions:                 # optional named conditions
        onPaper: {truthy: packet}
      counts:                     # optional counts in the heading
        - label: on the packet
          when: {ref: onPaper}
      columns:
        - header: Key
          field: key
          code: true
          required: true
        - header: Flags
          flags:
            - text: "{key} on paper"
              when: {ref: onPaper}
```

Conditions are `truthy`, `notFalse`, `all`, `any`, `not` and `ref`. A missing marker, a required field that is empty and an unknown key are exit 2.

### Plan and report an alert drill

`inventory metrics drill plan --site drill.yml [--at 2026-09-01T12:00] [--refuse-outside-window]` prints clock times for a drill: when the source stops, when it must come back, the latest start that still fits the window, and a verdict. It changes nothing. `inventory metrics drill report --site drill.yml --window 12h [--timeout 10]` reads, over the required `--window` lookback (which has to reach back past the start of the drill), a VictoriaMetrics instant query of `ALERTS` and prints whether the drilled alert reached firing, what else fired, and, when declared, notifications sent and failed. A store that cannot be read (`UNPROVEN`) and an invalid declaration exit 2; a plan that `--refuse-outside-window` refuses exits 1.

```yaml
version: 1
alert: CanaryStale
window: {start: "23:00", end: "06:00"}   # local, may cross midnight
requiredDownSeconds: 1800
restartMarginSeconds: 300
restartUnit: canary-restart               # optional
metricsUrl: http://metrics.example.test:8428   # needed by report only
notificationIntegration: ntfy             # optional
```

### Report the tokens each agent harness spent

`inventory metrics agent-usage --site samples/homelab/agent-usage/site.yaml [--window 7d] [--json] [--timeout 10]` reads the token counters of the declared coding-agent harnesses from a VictoriaMetrics store and prints one table by harness, agent and model, largest output first, with each row's share of all output tokens. It reports tokens only, never a price. No harness is built in: the declaration names each one's counter and labels.

```yaml
version: 1
metricsUrl: http://metrics.example.test:8428
harnesses:
  - name: opencode
    metric: gen_ai_client_token_usage_total
    function: increase                 # cumulative counters; sum_over_time for delta ones
    labels:
      model: gen_ai_request_model
      agent: gen_ai_agent_name         # optional
      source: request_source           # optional: names the requests without an agent
      tokenType: gen_ai_token_type
    tokenTypes:                        # the harness's value: input, output, cacheRead or cacheWrite
      input: input
      output: output
```

A harness that keeps one counter for each token kind, as the OpenTelemetry GenAI conventions do, declares `metrics` in place of `metric`, `labels.tokenType` and `tokenTypes`:

```yaml
  - name: hermes
    function: increase
    metrics:                           # input, output, cacheRead or cacheWrite: that kind's counter
      input: gen_ai_client_inference_usage_input_tokens_total
      output: gen_ai_client_inference_usage_output_tokens_total
      cacheRead: gen_ai_client_inference_usage_cache_read_input_tokens_total
      cacheWrite: gen_ai_client_inference_usage_cache_write_input_tokens_total
    labels:
      model: gen_ai_request_model
      agent: gen_ai_agent_name         # optional
```

Harnesses that share counter names are told apart by `match`, an optional map of label values that every series of the harness has, such as `match: { service_name: hermes }`. It works with both forms, and its values are limited to letters, digits, `_`, `-` and `.`.

A harness declares exactly one of the two forms, and each counter belongs to one token kind. Under those conventions the input counter includes cached tokens and the output counter includes reasoning tokens.

The command sends one instant query for each harness, `sum by (<agent>, <source>, <model>, <token type>) (<function>(<metric>[<window>]))`, leaving out the labels that are not declared. For a harness with `metrics` the query is `sum by (<agent>, <source>, <model>, __name__) (<function>({__name__=~"<counter>|<counter>"}[<window>]) keep_metric_names)`. The metric and label names must be plain identifiers, the function one of the three below, and the window is a whole number of up to four digits followed by `s`, `m`, `h`, `d` or `w`; anything else is refused before a query is sent. A series without the agent label is reported as its `source` value in parentheses, such as `(auxiliary)`, when that label is declared and set, and as `(main)` otherwise. A series with an agent ignores its source. A series without the model label is reported as `(unknown)`. A token type that `tokenTypes` does not list is left out. A `-` in the table, or `null` in the JSON, means that the store has no series for that count, which is not a count of zero.

A harness without any series in the window prints `<name>: no data in window`, and one whose series all have undeclared token types says so. The JSON is an object with `window`, `rows`, `noData` and `undeclaredTokenTypes`, where the last two name those harnesses. The command exits 0 when every harness was answered, even without data. An invalid declaration or option, a refused query (`REJECTED`) and an unavailable store or unreadable result (`UNPROVEN`) exit 2 and print no table.

`function` is required and has no default, because it has to match the temporality the harness exports with. Use `sum_over_time` for delta temporality, where each stored sample is an increment, and `increase` or `increase_pure` for cumulative temporality, where each sample is a running total. The wrong choice silently gives wrong totals: the command cannot detect it. `increase` and `increase_pure` differ in how they count the first sample of a new series, which matters for many short sessions.

Check the totals against another source, such as the harness's own usage log, before trusting them, because a store can lose delta samples. Harnesses may also differ in whether their input count includes cached tokens; the command does not adjust for that.

### Export the tokens agent harnesses recorded

`inventory metrics agent-usage-export --site export.yml [--timeout 10]` sends the token usage that coding-agent harnesses recorded in a local ledger to one OTLP/HTTP address, as cumulative counters named after the OpenTelemetry GenAI conventions. A harness only appends lines; the command owns the totals, the encoding and the request, so every harness exports the same shape.

```yaml
version: 1
otlpUrl: http://metrics.example.test:8428/opentelemetry/v1/metrics   # the full address, and the only destination
ledger: usage                                                         # a directory, relative to this file
```

An address behind a login takes an optional `login`, in this declaration and in the one of `metrics agent-usage`:

```yaml
login: { username: reporter, passwordRef: METRICS_PASSWORD }   # passwordRef names an environment variable or a mapped credential
```

The address must then be `https`, or `http` only for a loopback address. The login is sent as HTTP Basic authentication. Without the password nothing is sent and the command exits 2 with `UNPROVEN`; an export has saved its totals by then, so the next run sends them.

A harness appends one JSON object per model call, on its own line, to `usage.jsonl` in the ledger directory:

```json
{"harness":"hermes","provider":"anthropic","model":"model-a","agent":"build","input":100,"output":20,"reasoningOutput":5,"cacheRead":70,"cacheWrite":10}
```

`harness` is 1 to 64 letters, digits, `_`, `-` or `.`; `provider` and `model` are required and `agent` is optional, each at most 256 characters. `input` and `output` are required, the other counts default to 0, and every count is a whole number from 0 to 2^53. The counts have the meaning of the conventions: `input` includes the cached tokens that `cacheRead` and `cacheWrite` also count, and `output` includes the reasoning tokens. A harness that reports them separately adds them before it writes the line. Other fields are ignored.

Each run adds the complete lines it has not read yet to the running totals in `totals.json`, saves them, and sends every total in one protobuf request. The five counters are `gen_ai.client.inference.usage.input_tokens`, `.output_tokens`, `.reasoning.output_tokens`, `.cache_read.input_tokens` and `.cache_write.input_tokens`, with the unit `{token}` and the attributes `gen_ai.operation.name` (`chat`), `gen_ai.provider.name`, `gen_ai.request.model`, `gen_ai.agent.name` when the line has an agent, and `gen_ai.token.modality` (`unknown`). Each harness is its own resource, with `service.name` set to the harness and `service.instance.id` to a random identifier that is created with the totals and tells one machine's ledger from another's.

The start time of every point is the time the totals were created, and it never changes, because a new start time tells a store that the counter was reset. That is why the request is encoded here and not by a metrics SDK, which takes the start time from the running process.

The command prints `{"exported":true,"lines":<new lines>,"series":<series>}` and exits 0. Without a ledger and totals, or while another export holds `export.lock`, it prints `{"exported":false,"reason":"..."}`, sends nothing and exits 0. It exits 2 and sends nothing for an invalid declaration, an unreadable totals file, and a ledger line that is not a usage record, which it names by number (`REJECTED`); the totals do not move, so correct or remove that line and run again. When the endpoint cannot be reached or does not accept the request, the command exits 2 with `UNPROVEN`: the totals are already saved, and the next run sends them again, so nothing is lost. No message contains the address.

The ledger is only ever appended to. To start a new one, empty or delete `usage.jsonl` while no harness is writing: a ledger shorter than the part already read is read from its start, and its lines add to the totals. Keep `totals.json`; without it every counter starts again from zero under a new instance identifier.

In `metrics agent-usage`, declare such a harness with `metrics`, `function: increase_pure` and `match: { service_name: <harness> }`; the store's names for the counters and labels depend on its naming options.

### Record what an apply lane did

`inventory metrics record-run --site record.yml --exit-code <n> (--lane <name> | -- <ansible command>) [--no-push]` records when an apply lane last ran and last worked, and what it exited with, as a local state file and as three pushed series per lane.

```yaml
version: 1
pushUrl: http://metrics.example.test:8428/api/v1/import/prometheus
stateFile: state/apply-lanes.json   # relative to this file
prefix: apply_lane                  # the metric name every series starts with
```

The series are `<prefix>_last_run_timestamp_seconds{lane}`, `<prefix>_last_success_timestamp_seconds{lane}` and `<prefix>_exit_code{lane}`, each stamped with the run's time in milliseconds. A failed run moves the last run and the exit code but keeps the last success, which is 0 for a lane that never worked, so a lane that fails every night and a lane nobody runs read differently. With `-- ansible-playbook ...` the lane is the playbook's stem and a check run (`--check`, `-C`, `--syntax-check`, `--list-tasks`, `--list-hosts`) or another program records nothing; arguments are matched one by one, so an extra-var value of `--check` does not silence a live apply. A lane is 1 to 64 letters, digits, `-`, `_` and `.` starting with a letter or digit, and the exit code is 0 to 255; anything else is refused before the state or the store is touched, so no value can break out of a label.

The state file is replaced atomically and is readable only by its owner on Unix. The command runs after the apply it describes and never changes that apply's result: a store that cannot be reached, refuses the body or is slow leaves the exit code 0, prints a `NOTE` that names the reason but not the URL, and the state file is written either way. Exit 2 is reserved for a declaration, lane or exit code that cannot be trusted and for a state file that cannot be written.

## Resolve TrueNAS pool discovery

Use `inventory storage resolve-pools --input snapshot.json` to reconcile a declaration with observations from the selected appliance. Use `--input -` to stream private inventory on standard input. The command accepts up to 8 MiB of UTF-8 JSON. It writes one JSON document after every pool has resolved successfully. A diagnostic and exit code 2 indicate that the snapshot needs review.

Read the boot devices with `boot.get_disks` and supply its nonempty result under `bootDisks`. Request `disk.query` with `extra.pools` set to `true` and include `pool` in the selected fields. Each selected disk needs an explicit pool name or JSON null. Boot devices and disks reserved by another active pool are rejected, including spares.

The version 1 input contains `desired` pool declarations, the result arrays of `disk.query` and `pool.query` under `disks` and `active`, and the completed `pool.import_find` result under `importable`. A site adapter can supply these arrays and render the returned `pools` as its native variables. The following declaration selects an importable mirror by its expected serials.

```json
{
  "version": 1,
  "desired": [{"name": "backups", "topology": {"data": [{"type": "MIRROR", "disk_identifiers": [
    {"expected_serial": "sample-left"}, {"expected_serial": "sample-right"}
  ]}]}}],
  "bootDisks": ["vdc"],
  "disks": [
    {"identifier": "sample-bay-1", "serial": "sample-left", "devname": "vda", "pool": null},
    {"identifier": "sample-bay-2", "serial": "sample-right", "devname": "vdb", "pool": null}
  ],
  "active": [],
  "importable": [{"name": "backups", "guid": "3271"}]
}
```

For an active pool, the result records the observed GUID as `match_guid` and preserves native vdev child order. It checks the declared GUID, allocation classes, vdev types and declared member counts. For an importable pool, it records `import_guid` and resolves the declared disk identifiers or expected device facts in declaration order. Supported allocation classes are `data`, `cache`, `log`, `special` and `dedup`. Ambiguous or incomplete observations require a fresh snapshot or a corrected declaration.

## Authoritative DNS records

Supply the site-owned native `technitium_dns` declaration to `dns-records`. The operator supports primary Technitium v15 zones with one managed A, TXT or SRV record for each owner and type. Each record can set a TTL, an administrative comment and a disabled flag. A zone can declare externally owned records with an owner glob, a type and a reason.

```yaml
technitium_dns:
  default_record_ttl: 600
  zones:
    - name: workshop.test
      records:
        - {name: storage.workshop.test, ip: 192.0.2.43}
        - {name: _dav._tcp.workshop.test, type: SRV, priority: 0, weight: 5, port: 8443, target: storage.workshop.test}
        - {name: _dav._tcp.workshop.test, type: TXT, text: path=/calendar}
      allow_unmanaged:
        - {name: "lease-*.workshop.test", type: A, reason: DHCP registrations}
```

```sh
inventory dns-records summary --records records.yml
inventory dns-records plan --records records.yml --api https://dns-admin.workshop.test --user dns-records --password-env SITE_DNS_PASSWORD
inventory dns-records verify --records records.yml --api https://dns-admin.workshop.test --user dns-records --password-env SITE_DNS_PASSWORD --dns-server 192.0.2.53
inventory dns-records apply --records records.yml --api https://dns-admin.workshop.test --user dns-records --password-env SITE_DNS_PASSWORD --dns-server 192.0.2.53
```

`plan` reports pending changes without writing. `apply` creates missing primary zones and records and updates the exact current record data. An unexpected zone type or multiple live records at a managed owner and type prevents writes across the plan. External records stay in place and appear in the report. An unexpected external record causes `verify` to fail.

`verify` and `apply` use BIND `dig` on PATH to query the supplied authoritative listener directly over TCP. Set `--dns-port` when the listener uses a port other than 53. Success requires matching authoritative TTL and record data. A disabled owner requires an authoritative negative response with the selected zone's SOA. The administration API uses a short-lived bearer session. Its password comes from the environment variable named by `--password-env`, which defaults to `TECHNITIUM_PASSWORD`.

### Scoped recovery overrides on a secondary server

`inventory dns-records recovery plan|verify|apply --site recovery.yml --service <key> --target standby|primary [--ack]` repoints a few named services during recovery on a secondary Technitium server. It does not edit the secondary parent zone. Each override is a small child zone named exactly like the service name, and the server answers from that child zone while it exists. The declaration is validated in full before the credential is read or the server is contacted.

```yaml
version: 1
endpoint: https://dns2.example.test
admin:
  username: dns-recovery
  passwordRef: SECONDARY_DNS_PASSWORD
ttl: 30
owner: recovery-v1
targets:
  standby: 192.0.2.33
  primary: 192.0.2.34
names:
  vaultwarden: vault.example.test
  authentik: auth.example.test
```

Only the names under `names` can be selected, and `--service` takes the key. `targets` must define exactly `standby` and `primary`; `--target` is required, so that no run repoints a name by omission. The endpoint must be HTTPS, or HTTP on a loopback address for a tunnel. `apply` requires `--ack`: isolation of the primary and readiness of the replacement are the recovery controller's prerequisites, and this tool does not check them.

`plan` and `verify` only read. `verify` exits 1 until the server holds exactly the declared record. `apply` creates the child zone as a Primary zone with one address record at its apex (declared `ttl`, comment `owner`, enabled), or replaces that record in place, then reads the server again and succeeds only when the readback matches. To release the override, run `apply --target primary`: that points the name back at the primary address. Nothing is ever deleted and a parent zone is never converted. The tool refuses, without a change, a child zone that is not an enabled Primary zone, holds a record type other than SOA, NS and A, holds more than one address record or one that is not at the apex, or whose address record does not carry the declared `owner` comment. Refusals and failures print fixed text, never anything the server said, and the report is JSON that never contains the password or a session.

### Validate a Home Assistant configuration

`inventory home-assistant validate --image <registry/repository@sha256:digest> --configuration <staged-configuration.yaml> --http-settings <http-settings.json>` runs the image's `check_config` command and its separate HTTP storage schema. The site supplies the exact configuration assembled by its delivery workflow and the HTTP settings object that the appliance stores. Preload the pinned image on the local Linux Podman controller. The validator takes a private snapshot of the YAML (up to 1 MiB) and passes the HTTP settings (up to 128 KiB) over standard input to a second isolated container. Each process has a two-minute deadline. Both results are reported with configuration values omitted.

For a self-test, stage a configuration containing an invalid integration setting and an independently invalid HTTP settings object, then add `--expect-rejection`. Both native validators must report their own schema failure. A missing image, schema import failure, timeout or interrupted check requires another run.

### Reconcile the Home Assistant owner and location

`inventory home-assistant plan --site home-assistant.yml`, `apply` and `verify` reconcile the appliance's first account, its four onboarding steps and the core location with a private site declaration. The first account Home Assistant creates is its permanent owner, so the declaration names that login and the tool never accepts it as an argument.

```yaml
version: 1
endpoint: https://home.example
owner:
  username: emergency
  name: Site owner
  language: en
  passwordRef: HOME_ASSISTANT_OWNER_PASSWORD
location:
  latitude: 42.34567
  longitude: -98.45678
  elevation: 35
  country: US
  time_zone: America/Chicago
```

Every field of these four sections is required; the optional `people`, `camera`, `configuration`, `backupTarget` and `restore` sections are described below. The username is lowercase, coordinates carry at least four decimal places, the country is an uppercase two-letter code and the time zone is an IANA name. `passwordRef` names the environment variable that supplies the owner password. The endpoint is the appliance origin without a path. Plain `http` is accepted for appliances that serve only a trusted local network; the password and login grants then cross that network unencrypted, so prefer `https`. The declaration is validated in full before the credential is read or the appliance is contacted.

`plan` lists the pending onboarding steps and each location field that differs, then exits successfully. `verify` performs the same reads and fails when anything is pending. Neither sends a write. `apply` creates the owner when the appliance has none, completes the remaining steps in their native order and sends the declared location over the authenticated WebSocket API after the session confirms the owner. It then logs in again and requires a second read of the onboarding state and `/api/config` to match before reporting success. A repeated run reports `No changes.`

After a restart a fully onboarded appliance removes its onboarding route. The tool then requires an owner login and the loaded onboarding component instead. An interrupted or refused run changes nothing further and can be repeated. Every login grant obtained during a run is revoked before exit, and a failed revocation fails the run. Output names steps and field names only.

### Reconcile personal Home Assistant accounts

`inventory home-assistant accounts plan --site home-assistant.yml`, `apply` and `verify` give each declared person a personal administrator account with a login in Home Assistant's `homeassistant` auth provider. The owner account created by onboarding is the break-glass login and never becomes a person. Add a `people` section to the same site declaration that the owner and location commands read:

```yaml
people:
  - username: alex
    name: Alex Example
    passwordRef: HOME_ASSISTANT_ALEX_PASSWORD
  - username: blake
    name: Blake Example
    passwordRef: HOME_ASSISTANT_BLAKE_PASSWORD
```

Logins are lowercase without spaces, and neither a login nor a `passwordRef` may repeat or equal the owner's. Up to 50 people are accepted. The tool reads no roster of its own; the site decides who is listed.

The tool signs in as the declared administrator (an account that is not the owner; the owner only with `--reset-password`) and uses the native WebSocket commands, which have no REST equivalent and no stability guarantee. `plan` lists `create`, `promote` (an existing person lacking the administrator group) and, with `--reset-password`, `set-password`, then the logins of undeclared accounts and a count. It exits successfully. `verify` reads the same state and fails when anything is pending. Neither sends a write. `apply` reads every needed password before the first write, so one missing variable changes nothing. It creates the account and its credential with the declared password. It then signs in again with the same account, the administrator or, with `--reset-password`, the owner, and requires the fresh listing to match, and signs in as each created or reset person with the declared password. Every login grant is revoked before exit.

A password is set only when the account is created, because Home Assistant lets each person change their own. `--reset-password` forces the declared password back onto existing accounts and is intended for a rotation. Accounts that the declaration does not name are reported as `undeclared:` and are never changed or deleted, and the owner is never modified. A declared login that already belongs to the owner is reported as `refuse-owner`, fails `verify`, and makes `apply` stop before any change because ownership cannot be moved. If the credential step is refused after an account was created in the same run, that one new account is removed again so a retry does not create a duplicate. Output names logins and actions only.

### Reconcile the Home Assistant camera entry

`inventory home-assistant camera plan --site home-assistant.yml`, `apply` and `verify` create the configuration entry of an MJPEG camera through the REST config flow of the `mjpeg` handler. Add a `camera` section to the site declaration:

```yaml
camera:
  name: Hall camera
  address: camera.example
  username: viewer
  passwordRef: HOME_ASSISTANT_CAMERA_PASSWORD
  port: 4444
  streamPath: /video/mjpeg
  stillPath: /video/snapshot
  verifyCertificate: false
```

Every field is required: `port`, `streamPath` and `stillPath` belong to the camera application, so none is assumed, and `verifyCertificate` states whether Home Assistant validates the application's certificate. The address is a pinned host name or IPv4 address, because an entry pointed at a DHCP lease breaks silently on the next reconnect. The tool never discovers or defaults it, and it refuses to run without the application password, because an entry created before the application has a password publishes the room to the network. A camera application that serves HTTPS with a certificate that no authority signs declares `verifyCertificate: false`, and the entry is then created without certificate verification; that weaker setting is a declared decision, never a default.

The tool reads the existing entries of the `mjpeg` handler and does nothing when one already carries the declared name, so a rerun is a no-op and no second entity appears. It never lists, resumes or aborts flows that it did not start. `plan` reports `create: camera entry` and exits successfully, `verify` fails while the entry is missing, and `apply` creates it and then reads the entries again with a fresh login. Home Assistant answers a camera it cannot reach with a form and an error rather than an exception. The tool treats that as failure, aborts only the flow it started and creates nothing. The address and application password never appear in output. The declaration is validated in full before any credential is read.

### Deliver Home Assistant configuration and HTTP settings

`inventory home-assistant config stage|check|plan|apply|verify --site home-assistant.yml` stages, checks and delivers the declared configuration files. Add a `configuration` section to the site declaration:

```yaml
configuration:
  directory: homeassistant                    # relative to the declaration; every *.yaml file in it is declared
  ingress: https://home.example/              # optional; the published name that proves the settings
  beginMarker: "# >>> managed, do not edit"   # optional; the lines that bound the region this tool owns
  endMarker: "# <<< managed"
```

The directory holds one file per top-level key of `configuration.yaml`, plus `http.yaml`. The files other than `http.yaml` belong between two marker lines of `configuration.yaml`, verbatim, in name order. Everything outside the markers is left as it is. `http:` is read from `http.yaml` and travels a different road, because from Home Assistant 2026.8 the appliance migrates `http:` out of `configuration.yaml` once and then ignores it. Its settings go to the appliance's HTTP store through the native `http/config`, `http/config/configure` and `http/config/promote` WebSocket commands.

This tool never writes a file on the appliance, and it neither opens SSH nor reaches the Supervisor. `stage` therefore only reads and writes local files: `--current` is a copy of the appliance's `configuration.yaml` (without it the stock file of a fresh appliance is used), `--output` receives the merged file and `--http-settings-output` receives the `http:` settings as JSON. Those are the exact inputs of `inventory home-assistant validate`, so the validated bytes are the delivered bytes. `--selftest` stages two deliberately invalid inputs instead, to run `validate --expect-rejection`. Staging refuses a declared key that `configuration.yaml` already declares outside the region, a region whose markers are not closed exactly once, a rewrite that would not keep what was already in the file, a directory without `http.yaml` and a directory without any other file. Whoever can write the file on the appliance delivers the staged file; the tool cannot.

`check` asks the appliance to validate the configuration it holds (`POST /api/config/core/check_config`) and fails on anything but `valid`. It prints nothing of the appliance's explanation. `plan` and `verify` read the check, the stored HTTP configurations and, when `ingress` is declared, the status of the published name. They report `pending:` items: `http-settings` (the stored settings lack a declared key; an address and the network the appliance normalises it into count as the same), `promote-http` (a staged trial waits for its confirmation), `configuration.yaml` (only when `--appliance-configuration <copy>` is supplied and lacks the declared region) and `ingress` (the published name answers 400, which is how Home Assistant refuses a forwarded-for header from a proxy it does not trust). `plan` exits successfully, and `verify` also fails when the check fails.

`apply` runs the check first. A configuration that the appliance rejects blocks everything: nothing is staged and nothing restarts, even with `--restart`. A supplied copy that lacks the region also blocks it, because this tool cannot write that file and the restart that follows would only prove nothing. Then it stages the whole HTTP configuration, with the declared keys laid over the stored ones, because the command replaces rather than patches. The appliance restarts itself into a staged trial, so one restart loads the files and the settings. When nothing is staged but the published name disagrees with what is stored, or `--restart` is given because the file was delivered another way, the tool calls the appliance's own restart service. It requires the appliance to stop answering, which proves the restart began, then requires it to answer again, then confirms the trial before its five-minute automatic revert and finally reads everything again with a fresh login. `--restart` is the only full restart; no reload service is called. Every wait is bounded and a slower appliance is a failure. A published name that answers 502, 503 or 504, or does not answer, proves nothing and stops every verb before any change.

### Compare the declared Home Assistant backup mount

`inventory home-assistant backup-target plan|verify|confirm --site home-assistant.yml --live mounts.json` compares the mount that the appliance must write its backups to with the Supervisor's mount listing that you supply. The Supervisor does not listen on the network and a plain Home Assistant container has none, so this command reads files only: it needs no credential and sends no request. Whoever can reach the Supervisor saves the answer of `GET /mounts` and applies the changes. Add a `backupTarget` section:

```yaml
backupTarget:
  name: nas_backups
  server: nas.example
  path: /export/ha-backups
```

The mount is an NFS mount with the usage `backup`, which is what makes it a backup target and not a folder that backs up nothing. `plan` reports `create`, `update` (the mount exists with another type, usage, server or path, which sends backups where nothing pushes them off the box) and `set-default` (the mount is not the default backup location, so the appliance keeps writing to its own storage) and exits successfully. `verify` fails on any of them. `confirm` also requires the mount's `state` to be `active`, because a declared but dead target is worse than none.

### Prove a Home Assistant restore

`inventory home-assistant restore verify|confirm --site home-assistant.yml` proves that an archive restored from the off-box repository is one that the appliance accepts and lists. Add a `restore` section:

```yaml
restore:
  agentId: hassio.local
```

The agent is the appliance's own storage and must not be the location the archive came from; a declaration whose `agentId` is `hassio.<backupTarget name>` is refused. `verify --archive-root <directory>` takes the newest `.tar` below the directory (an empty tree is a restore that did not happen, not a site without backups), checks locally that it holds `backup.json` with a usable slug and a `homeassistant` payload, and only then signs in and uploads it to the agent through `/api/backup/upload`. It reports the `backup_id` and the archive's date. `confirm <backup_id>` fails unless the appliance's `backup/info` lists the backup at the declared agent, so an appliance that is reachable but holds nothing fails, and so does an upload that core recorded as a failure at that agent. `--remove-drill-copy` removes the drill's own copy afterwards and nothing else. When the declared agent is the only location that holds the backup, core's `backup/delete` is used. When other locations hold it too, core's delete is never sent, because it removes a backup from every location. If the agent is `hassio.local` (the appliance's own storage), the tool instead sends the Supervisor's `DELETE /backups/<id>` with `{"location": null}` (null is local storage) through core's `supervisor/api` WebSocket command, which core relays only for an administrator. For any other agent the tool refuses and deletes nothing. After the delete the tool reads the listing again and fails unless the agent no longer holds the backup and every other location still does, exactly as before; a refused or ambiguous delete is one failure, is not retried, and never falls back to the delete-everywhere command. A delete that reports no error and removes nothing fails.

The delete that leaves the other locations alone goes through the appliance's Supervisor, which the tests can only imitate. Before relying on it, confirm it once on a real appliance:

1. Run `restore verify`, then `restore confirm` without `--remove-drill-copy`, and check that the backup is listed at both the local storage and the other location.
2. Run `restore confirm --remove-drill-copy` and expect exit 0 with a line that names the locations still holding the backup.
3. Check independently that the other location still has its file and that the local copy is gone.
4. Repeat with a sign-in that is not an administrator and expect exit 2, no retry and nothing deleted anywhere.

## Govern a Forgejo instance

`inventory forgejo protection plan|apply|verify --site forgejo.yml` converges the branch protection of declared repositories. `inventory forgejo protection audit --site forgejo.yml` finds merges that landed before their required checks were green. `inventory forgejo access plan|apply|verify --site forgejo.yml` converges the members of one organization team and the SSH keys of declared people. All read one private, versioned declaration. The declaration names the account that owns each API token and the environment variable that holds it, and never holds the token. Both are required, and there is no default account name. The tool reads the whole declaration before it reads the token or sends a request, and no output contains the token.

```yaml
version: 1
server: https://forge.example
operator:                             # a site administrator: the account behind the token of protection, access, runners queue and verify, and user-owned runners mint
  account: operator-example           # the Forgejo login; the token must belong to exactly this account (compared without regard to case)
  tokenRef: FORGEJO_ADMIN_TOKEN
delegate:                             # optional: needed only by protection audit and the mint of an organization runner; must be a different, non-administrator account
  account: delegate-example
  tokenRef: FORGEJO_DELEGATE_TOKEN
protection:
  repos:
    - repo: acme/widgets
      branch: main                    # default: main
      statusChecks:
        - "ci / build (pull_request)"
      requiredApprovals: 1            # default: 0
      deleteBranchAfterMerge: true    # repository setting; default: false
      # optional, with their defaults: enablePush false, applyToAdmins true, blockOnOutdatedBranch false,
      # dismissStaleApprovals true, blockOnRejectedReviews true, requireSignedCommits false
  unprotected:
    - repo: acme/scratch
      reason: scratch space with no merge gate
  knownOverrides:                     # optional: merges that were looked at; see Audit
    - repo: acme/widgets
      pull: 12
      reason: the runner was down, every check passed afterwards
      mergedAt: 2026-03-01T10:00:00Z                               # optional, informational
access:
  organization: acme
  team: Owners                        # default: Owners
  admins:
    - alice
    - bob
  keys:                               # optional; public keys are declared inline
    - login: alice
      publicKeys:
        - "ssh-ed25519 AAAAC3NzaC1lZDI1NTE5AAAAI... alice@laptop"
```

`server` is an HTTPS origin; plain HTTP is accepted only for a loopback address. Each command needs its own section, and every key is checked exactly.

### Accounts and privileges

Before any other request, every command asks `GET /api/v1/user` (scope `read:user`) and compares `login` with the declared account. A mismatch, or an account whose `is_admin` does not fit the command, exits 2 with a message that names the account; nothing is changed and no token is printed. No account name is assumed.

- `operator` must be a site administrator (`is_admin`) for `protection plan|apply|verify`, `access plan|apply|verify`, `runners queue`, `runners verify` and the mint of a `kind: user` registration. They use `/admin/*` routes, which Forgejo guards with `reqSiteAdmin()` and the `read:admin` or `write:admin` scope, or they conclude that nothing else exists from a repository listing that Forgejo narrows for any other account. Scopes: `read:admin` and `read:repository` to read, plus `write:repository` for `protection apply`, `write:organization` and `write:admin` for `access apply`. A user-owned mint creates a temporary `write:user` token for that user, which needs `write:admin`.
- `delegate` must not be a site administrator for `protection audit` and for the mint of an organization registration. `audit` reads branch protections, closed pull requests and commit statuses of the declared repositories, which needs repository admin (`reqAdmin()` on `/repos/{owner}/{repo}/branch_protections`) and `read:repository`. An organization runner registration needs `reqOrgOwnership()` (an organization owner, or a site administrator) and `write:organization`. A site administrator is refused there because the check can only prove the least privilege when the account has no more.

Sources: <https://forgejo.org/docs/latest/user/token-scope/> and <https://codeberg.org/forgejo/forgejo/raw/branch/forgejo/routers/api/v1/api.go>.

Protection:

- `plan` and `verify` only read. `plan` exits 1 only when `apply` would be refused. `verify` exits 1 on any drift or refusal.
- `apply` creates or patches the declared rules and repository setting, reads everything again and requires a match. Exit 2 means it refused before writing anything.
- `applyToAdmins: false` is rejected. A rule that exempts the people who merge is not protection.
- A rule with neither a status check nor a required approval is rejected. Name such a repository under `unprotected` with a reason.
- `apply` is refused when a required status context was never reported on the last five pull requests of the repository, or the repository has no pull request: such a context would block every pull request forever while the settings page still looks correct. It is also refused for a listed repository that is neither declared nor exempt, a declared or exempt repository that is not listed, an exempt repository that still has a rule, a rule on a branch that is not the default branch, and an empty listing.
- Rules that the declaration does not mention are reported and never deleted.

Audit:

- `audit` only reads. For every declared repository with required status checks it reads the last 30 closed pull requests (most recently updated first), keeps the merged ones that were merged after the branch rule was created, and reads each head commit's statuses. A check counts against a merge when its first `success` came after the merge and either the head carries a status for that context or the repository was already reporting the context by the merge time. Any state counts as proof that a context was being reported. A context that did not exist yet does not make older merges look forced.
- Times are compared as instants. A green at exactly the merge time is not late.
- A merge that no `knownOverrides` entry (matched by repository and pull request number) explains is printed as `OVERRIDE` and makes the audit exit 1. An explained merge is printed as `ACKNOWLEDGED` with its reason and does not fail the audit. Nothing can stop a site administrator merging past a check and Forgejo keeps no audit log, so the audit is detection, not restriction. Run it next to `verify`; `verify` does not repeat it.
- A known override needs `repo` and `pull`. `reason` is required, because an unexplained override is what the audit exists to show; `mergedAt` is optional and, like `reason`, is not used to match. The same pull request may not be listed twice.

Access:

- `plan` reports who `apply` would add. `verify` exits 1 when a declared person who has an account is missing from the team.
- A declared person with no account yet is reported as pending first login and is not an error.
- People in the team who are not declared are reported and never removed. `apply` adds the missing people, then reads again and requires a match.
- `keys` declares SSH public keys per login; the person need not be in `admins`. A key is identified by its type and base64 body, never by its comment. `plan` and `verify` report a declared key that the account lacks as `DRIFT`; `apply` adds it under the first word of its comment as title, or `<login>-declared`, then reads the keys again and requires a match.
- A person with no account yet is reported as `declared ssh keys wait for first login` and is not an error. A live key of a declared person that is not declared is reported and never removed.
- A key that another account already holds is not detected in advance. Forgejo refuses to add it, `apply` prints `REFUSED`, exits 2 and stops, and nothing is moved or removed.
- Keys are validated before any request: one line, a type starting `ssh-`, `ecdsa-` or `sk-`, a base64 body, and an optional comment word of at most 128 characters. A person or key body may be declared only once.

### Actions runners of a Forgejo instance

`inventory forgejo runners mint|queue|verify --site forgejo.yml` operates the Actions runners of the instance. It reads the same declaration and token as the other `forgejo` commands; `mint` and `verify` need an optional `runners` section, which a declaration without one does not have, so existing declarations stay valid. `queue` needs no section.

```yaml
runners:
  refuseOnHosts:                      # optional: host names (first label) that mint refuses to run on
    - runner-host
  registrations:
    - owner: acme                     # organization or user that the registration grants
      name: ci                        # runner row name
      kind: organization              # organization (default) or user
      labels:                         # exact set the runner must offer; needed by verify
        - docker
      serves:                         # repositories that must see the runner; needed for kind: user
        - acme/widgets
```

Mint:

- `mint --site f.yml --owner acme --name ci --output ci.token` is not idempotent. It deletes every earlier runner row of that owner and name, registers a new one and writes the registration token to `--output`. The output must be a new file in an existing directory; it is created owner-only, never replaced, and checked before any request. The token is never printed, never put in a URL and never kept anywhere else. The uuid, which identifies the registration, is printed so that it can be recorded with the runner's own configuration.
- Re-registering disconnects the daemon, so `mint` refuses (exit 2, before any request) on a host named under `refuseOnHosts` and when `CI`, `GITEA_ACTIONS` or `GITHUB_ACTIONS` is set: that process would be the job that the daemon is running.
- A user registration cannot be minted by an administrator, because the call registers whoever is authenticated. The tool creates a token named `runner-register` for that user with the single scope `write:user`, registers with it, and deletes it again whether or not the mint worked. A token that cannot be deleted is named and fails the run.
- The earlier row is deleted first, so a registration that then fails leaves no runner under that name; the failure says so. Run the mint again.

Queue:

- `queue --site f.yml [--refuse-if-busy]` lists the jobs that the instance reports as waiting or running anywhere, not only for one owner, because work arrives through every registration. An empty list prints `OK` and exits 0. Without the flag a queue is news and the exit code is 0; with it, any job prints `REFUSING` and exits 1, so a caller stops before it stops a runner.
- An answer that cannot be read (HTTP error, wrong token, a shape that is not a list of jobs) exits 2 in both modes and is never read as idle. Forgejo answers JSON `null` for an empty queue; that, and only that, means idle.

Verify:

- `verify --site f.yml` only reads. For each registration it requires exactly one runner row of that name, the exact declared label set (a missing label queues jobs forever; an extra one is work nobody reviewed), and that every `serves` repository lists the runner as visible. It also fails when a repository with Actions enabled appears under no registration's `serves`, because its jobs compete for the same slots.
- The status that Forgejo reports (`idle`, `active`, `offline`) is printed and never decides the exit code. Forgejo calls a runner offline after one minute without a runner call, and a busy runner whose job prints nothing for a minute reads offline. Whether jobs are actually claimed is a question for a canary job, not for this field.
- A `kind: user` registration cannot be listed by an administrator, so it is read through the runners that its first `serves` repository lists as visible.

### Sign-in smoke check for Forgejo

`inventory forgejo smoke --site forgejo-smoke.yml [--timeout 10]` proves from outside that people can sign in. It needs no API token and makes no change:

```yaml
version: 1
server: https://forge.example.test
metricsRequireBearer: true
oidc:
  provider: https://auth.example.test
  slug: forgejo
  source: authentik
  clientId: forgejo
  secretRef: FORGEJO_OIDC_CLIENT_SECRET
breakGlass:
  user: forge-admin
  passwordRef: FORGEJO_BREAK_GLASS_PASSWORD
```

Only `version` and `server` are required. The declaration names environment variables and never holds a credential, and the whole file is validated before a variable is read or a request is sent. `--timeout` is the deadline of each request, ten seconds by default. No request is retried.

- `/api/healthz` must answer 200 with Forgejo's JSON report and a `pass` or `warn` status. A 200 error page from an ingress is not health.
- The sign-in page must answer 200, offer `/user/oauth2/<source>` when `oidc` is declared, and not link `/user/sign_up`. When the page was not served, the absence of registration is reported unproven, not passed.
- With `metricsRequireBearer`, an anonymous request to `/metrics` must answer 401. An anonymous 200 means the token is empty.
- OIDC half, with `oidc` declared: the provider's discovery document must be the declared provider's, as for Authentik, and the client credential is proven by a token request with a deliberately invalid code. `invalid_grant` passes, because the provider checks the client first, and `invalid_client` fails as the sign-in failure a person would see. A 200, a redirect or any other answer is unproven. The secret goes only to the declared provider origin.
- With the provider down the OIDC half fails by name and is not skipped: the discovery check and the credential check each print their own line, and the checks above and below still run.
- Break-glass: `GET /api/v1/user` with HTTP Basic must answer 200 as the declared login. A 401 or 403 is a `FAIL` with both readings, a changed password or two-factor authentication enabled on the account. Any other answer, including a redirect, is unproven. The read creates no token and no session.
- Every request is a GET except the one token request. The output never contains a password or a secret.
- Metrics store proofs, with `storeProofs` declared: see "Metrics store proofs" at the end of the Authentik smoke section; the section is the same.

## Govern an Immich instance

`inventory immich admin plan|apply|verify --site immich.yml` creates the first Immich administrator and converges the declared server settings, such as the OAuth block. `inventory immich photos verify-window` decides which photograph identifiers are proven present on the server by checksum. `inventory immich photos import` imports a folder of photographs through the server's HTTP API and proves the server took them. All read one private, versioned declaration. Passwords, API keys and the OAuth client secret are named by environment variable and never held by the declaration. The tool reads the whole declaration before it reads any credential or sends a request, and no output contains a password, key, client secret or access token.

```yaml
version: 1
server: https://photos.example.test       # https, or http only for a loopback address
admin:                                    # needed by admin, and by settings
  email: ops@example.test                 # the break-glass identity, a shared address, not a person's
  name: Site Admin
  passwordRef: IMMICH_ADMIN_PASSWORD
  admins:                                 # optional: people who become administrators once their account exists
    - alice@example.test
settings:                                 # optional; sections: oauth, storageTemplate, passwordLogin, backup, machineLearning, ffmpeg, job
  oauth:
    enabled: true
    issuerUrl: https://auth.example.test/application/o/photos/
    clientId: photos
    clientSecretRef: IMMICH_OAUTH_SECRET  # the only credential a settings section can carry, and only as a reference
    scope: openid email profile
    buttonText: Sign in with Example
    autoRegister: true
    autoLaunch: false
    mobileOverrideEnabled: false
    mobileRedirectUri: ""
  storageTemplate:
    enabled: true
    template: "{{y}}/{{y}}-{{MM}}-{{dd}}/{{filename}}"
  backup:
    database:
      enabled: true
      cronExpression: "0 02 * * *"
      keepLastAmount: 14
  machineLearning:
    urls:
      - http://ml.example.test:3003
  job:
    thumbnailGeneration:
      concurrency: 2
photos:                                   # needed by verify-window and import
  apiKeyRef: IMMICH_API_KEY               # the photo owner's key; Immich checksums are per user
  email: photos@example.test              # required with apiKeyRef: the non-administrator account that owns the key
  deviceId: sharedkernel-inventory        # default; the device that uploads are recorded under
  ignoreDirectories:                      # directory names an import never enters, such as a NAS thumbnail directory
    - "@eaDir"
  maxFileMiB: 4096                        # default; a larger file refuses the whole import before anything is uploaded
  minUploadMiBPerSecond: 1                # default; the slowest sustained upload rate accepted, which sets how long one file may take
  window:                                 # optional: member names of the export reports; the defaults are osxphotos report members
    fileField: filename
    identifierField: uuid
    failureFields: [error, missing]
    sidecarFlags: [sidecar_xmp, sidecar_json, sidecar_exiftool, sidecar_user]
```

Every key is checked exactly. Which settings and values to converge is site policy and lives in the declaration, not in the tool.

Administrator and settings:

- `plan` and `verify` only read. On a fresh instance they report that the administrator does not exist (`plan` exits 0, `verify` exits 1) and never create it. Otherwise they sign in, list differences as `PENDING` (plan) or `DRIFT` (verify) lines and end the session. An instance that already has an administrator with another identity or password is never changed: sign-in is refused, nothing is written and the command exits 2.
- `apply` creates the first administrator only when the instance reports that none exists (Immich allows this once), signs in, sets the display name, makes each declared person an administrator once their account exists, merges the declared values into the live settings document, reads everything again and requires a match. Settings are merged, never replaced: keys the declaration does not mention, for example `storageTemplate.hashVerificationEnabled`, are kept.
- A declared person who has no account yet is not drift: accounts appear on first single sign-on login, so that converges late.
- The local password sign-in form stays on. Immich has one global switch for it and the break-glass administrator signs in with it, so the tool always converges `passwordLogin.enabled: true` and refuses a declaration that sets it false.
- `admin.email` must not also be listed in `admin.admins`: a person's own address would make that person's single sign-on login link to the break-glass account.
- The OAuth client secret is compared with the stored one and reported as `oauth.clientSecret: does not match the declared secret`, never printed. A settings key that looks like a credential (`secret`, `password`, `apikey`) is rejected.
- Every command that signs in ends its session on every path out, including a failure and an interruption, and says so when Immich did not confirm.

Window check (`photos verify-window --site s.yml --candidates ids.txt --reports r1.json r2.json --out verified.txt`):

- Every media file that the reports hold for a candidate must still be in the staging tree and must come back from the server's checksum check (`/assets/bulk-upload-check`, SHA-1, asked in batches of 500) as a duplicate that is not in the trash. Anything else is a named gap and the candidate is not verified: a file the server lacks (half a Live Photo), a copy only in the trash, an export error or missing file, a candidate in no report, a candidate with only sidecars, a file gone from staging, a file over the size limit, an answer that omits a file.
- Reports are read in name order, which is time order, and the newest record of a file wins, so a later successful export supersedes an earlier failure. A failure that names no photograph verifies nothing at all.
- The output file only grows (identifiers already in it are kept) and is replaced in one step. It is never written empty, because an empty list can read downstream as no filter. The command exits 0 only when every candidate is verified. It never deletes, moves or modifies anything it reads.

Import (`photos import --site s.yml --source folder [--execute]`):

- Without `--execute` the run only reads: it scans the folder, hashes every media file and asks the server which checksums it holds, then reports what it would upload.
- The folder is always read recursively. Media is what the server's own `/server/media-types` accepts. Links are never followed out of the tree, and declared `ignoreDirectories` are skipped.
- Each file is streamed from a read-only open straight into the request, so memory use does not grow with the file. One upload may take two minutes plus the time the file needs at `minUploadMiBPerSecond` (a 4 GiB file at the default 1 MiB/s: about 70 minutes); a slower link than declared is cut off, reported as unconfirmed, and the next run resumes by checksum.
- No code path deletes, moves, renames or modifies a source file; there is no delete option. Files are opened read-only and streamed.
- Only files whose checksum the server does not hold are uploaded, once per distinct checksum, so a repeated or resumed import uploads nothing that already landed. A file held only in the server's trash fails the run and is named.
- The proof is the server's answer, not the upload's status: afterwards every file's checksum must come back as present, and an upload that created assets while the server's asset count did not grow is a failure (an import into the wrong account looks exactly like that).
- The login session is ended on every path out, including an interrupted run (exit 1; run the same command again to resume).

### Minimum privilege

`admin plan|verify|apply` need the administrator, by upstream design: `GET /admin/users` and `GET`/`PUT /system-config` are `admin: true` routes (immich-app/immich, server/src/controllers: `Permission.AdminUserRead`, `SystemConfigRead`, `SystemConfigUpdate`), and `admin.email` names the account explicitly. They cannot be done with an API key of an ordinary user.

## Audit and re-apply Authentik

`inventory authentik audit verify|export --site authentik.yml` lists the live Authentik objects and reports the ones that nothing accounts for. `inventory authentik blueprints plan|apply|verify --site authentik.yml` re-applies the blueprint instances that the site stages and reads each one back. Both read one private, versioned declaration. The declaration names the API token by environment variable and never holds it. The tool reads the whole declaration before it reads the token or sends a request, and no output contains the token. Every request carries the token as a bearer credential, and the client follows no redirect and keeps no cookie.

```yaml
version: 1
server: https://auth.example
operator:                             # a superuser: the account behind the token of audit, blueprints and the whole-directory people commands
  account: operator-example          # the Authentik username; the token must belong to exactly this account
  tokenRef: AUTHENTIK_TOKEN
delegate:                             # optional: needed only by people links and mfa-reset; must be a different, non-superuser account
  account: helper-example
  tokenRef: AUTHENTIK_DELEGATE_TOKEN
audit:
  declared:                           # kinds: flow, application, group, provider, policy, stage, propertyMapping,
    group:                            # outpost, brand, notificationRule, notificationTransport
      - ops-team
    application:
      - wiki
    provider:
      - wiki-provider
  liveOnly:                           # optional: objects that live only in the database, each with its reason
    - kind: brand
      identity: console.example
      reason: made in the console before blueprints existed
blueprints:
  pathPrefix: custom/                 # the path under which the site's own blueprints live
  instances:
    - custom/groups.yaml
    - custom/apps.yaml
```

`server` is an HTTPS origin; plain HTTP is accepted only for a loopback address. Each command needs its own section, and every key is checked exactly. A declared identity is the value that Authentik lists in the kind's identifying field: `slug` for flows and applications, `domain` for brands, `name` for the rest. Property mappings and outposts also match on their `managed` value.

### Accounts and privileges

Before any other request, every API command asks `GET /api/v3/core/users/me/` and compares the reported username with the declared account. A mismatch, or a privilege that does not fit the command, exits 2 and names the account; nothing is changed and no token is printed.

- `operator` must be a superuser (`is_superuser`) for `audit`, `blueprints` and the people commands `plan`, `apply`, `verify`, `offboard` and `posture`. Authentik filters every list by the caller's object permissions and answers 200 with a partial list instead of 403 ("viewing by `ObjectFilter`", authentik/rbac/permissions.py), and these commands infer absence from a list, so an under-privileged token would silently report a wrong state. `blueprints apply` additionally needs write permission on whatever the blueprint manages, which for an identity provider is administrator in effect. `identity verify` also proves the operator is a superuser, against the operator username that the identity service declares as `adminUsername`; `akadmin` is only the default bootstrap name and is never assumed.
- `delegate` must not be a superuser for `people links` and `people mfa-reset`: they need only `authentik_core.reset_user_password`, `authentik_core.view_user` and view and delete on the authenticator device models (authentik/core/api/users.py, devices.py). Grant them to a role, not to a superuser, since superusers bypass every permission check.
- The people group changes that `apply` and `offboard` make need `authentik_core.add_user_to_group` and `remove_user_from_group` and never `enable_group_superuser`; they run as the operator because they also read the whole directory.
- `/core/users/me/` reports `is_superuser` but not model permissions, so a missing model permission surfaces as an HTTP error, not as a refusal.

Sources: <https://docs.goauthentik.io/users-sources/access-control/permissions/> and <https://raw.githubusercontent.com/goauthentik/authentik/main/authentik/core/api/users.py>

Audit:

- Every request is a `GET` list. The tool walks every page of each audited kind, and fails rather than report from a partial list.
- Each object is classified once, in this order: declared, recorded live-only, managed by Authentik (its `managed` field names an owner), or unaccounted.
- `verify` prints the live-only, managed and unaccounted objects and a count line. It exits 1 when any object is unaccounted. Resolve each one by declaring it in a blueprint or by recording it under `liveOnly` with the reason it exists only in the database. An entry without a reason fails the declaration.
- `export` writes a JSON array of `kind`, `identity`, `managed` and `verdict` for every object, to standard output or to `--output`. It never writes a listed object, because a provider carries its client secret. The file is replaced atomically and is readable only by its owner. `export` exits 0 whatever the verdicts.
- The audit does not cover tokens, users, policy bindings or flow stage bindings. Accounts and tokens are reconciled by their own commands, and a binding has no name that the declaration and the listing share.

Blueprints:

- Authentik imports a blueprint only when its file hash changes, so a rotated `!Env` secret leaves the file byte-identical and the import is skipped. `apply` posts the re-apply call for each declared instance, then reads every instance back, and exits 1 unless each one ended `successful`.
- `plan` and `verify` only read. `plan` exits 1 only for a declared instance that does not exist. `verify` also exits 1 for any declared instance whose last import did not end `successful`.
- A declared instance that does not exist is a failure, and `apply` still applies the others. An apply that Authentik refuses is reported with its HTTP status and does not stop the others.
- Instances beneath `pathPrefix` that the declaration does not name are reported and never touched. Other instances, such as Authentik's own `system/` blueprints, are neither reported nor touched.

### People of an Authentik site

`inventory authentik people plan|apply|verify|links|mfa-reset|offboard|posture --site authentik.yml` manages the Authentik accounts of the people that the `people` section declares. It reads the same declaration. `plan`, `apply`, `verify`, `offboard` and `posture` use the operator token; `links` and `mfa-reset` use the delegate token (see Accounts and privileges). Other services that a person has an account on, such as a forge or a home automation appliance, have their own commands (`forgejo access`, `home-assistant accounts`); this command knows only Authentik.

```yaml
people:
  adminGroup: homelab-admins          # optional: its members must hold a confirmed second factor
  defaultPath: users                  # optional: default users
  handoff:                            # optional: further numbered steps on a set-password card; plain text, never a credential
    - Open the vault and create your master password.
  offboarding:                        # optional: steps in other services, printed as operator steps
    - Delete their file-share account
  members:
    - username: alice
      displayName: Alice Example
      email: alice@example.test
      groups: [family, homelab-admins]
```

- `plan` and `verify` only read. They report each difference (`DRIFT`), each declared person who has no password yet (`NOTE`), and each live account that nobody declared (`NOTE`, with `(superuser)` when it is one). Undeclared accounts are never changed. `verify` exits 1 on any difference. `verify --require-admin-mfa` also exits 1 while a declared member of `adminGroup` has no confirmed TOTP or passkey device; without the flag that is a note.
- `apply` creates a missing person without a password and sets name, address and active state to the declared values; any other field of an account (superuser, attributes, path of an existing account, password) is left alone. Group membership converges exactly: undeclared memberships of a declared person are removed. It refuses, before any change, while a declared group is missing in Authentik. It deletes nothing, and reads everything back and exits 1 unless the live state matches.
- No password is ever set, and no link or password is ever printed. A person who has not chosen a password gets a set-password link: Authentik emails it when it can (this needs an email stage, and the tool sends no stage, so a release that requires one answers 400 and the tool falls back), and otherwise the link is minted into the file named by `--links-file`, readable only by its owner, as one card per person that carries the login name. `apply` requires `--links-file` while anyone needs a link. `links --person a --person b --links-file f` mints fresh links on demand, for declared people with an account only. Minting needs a recovery flow on the active brand, which a stock release does not have; without one Authentik answers 400 and the run fails after the accounts were converged. Authentik stamps a password date even for an unusable password, so a person who was created without one is not noticed by a later run, and `links` is how they get a new link.
- `mfa-reset --person alice [--ack]` deletes the authenticator devices of one declared person so that they enroll again at their next login. It is a dry run without `--ack`, and it refuses an undeclared account, and a person who owns a device of a class that it does not know. A device is deleted only after its own class listing confirms that it belongs to that person. It warns when the paper-code device goes too and when an administrator is left with no second factor.
- `offboard --person alice [--ack]` reports every step in order, and with `--ack` disables the account first and then removes every group, and reads the result back. The account is never deleted, because its key is what the audit events naming the person refer to. Disabling first means that a failure halfway leaves an inert account and not an active one with half its access. Authentik rejects the tokens and sessions of a disabled account. It refuses `--ack`, before any change, while the declaration still declares the person (the next `apply` would enable the account again), and while the person is the owner of the API token in use. Their data is never touched; the report names what is left for the household to decide, and prints each `offboarding` step as an operator step.
- `posture` reads and reports, worst first, each declared member of `adminGroup` without a confirmed second factor (`no_second_factor`), each paper-code set with no code left (`recovery_codes_exhausted`) and each with two or fewer left (`recovery_codes_uncounted`). Codes are counted and dropped, never printed. It exits 1 when there is any finding.

### Sign-in smoke check for Authentik

`inventory authentik smoke --site authentik-smoke.yml [--timeout 10]` proves from outside what a person depends on to sign in. It needs no API token and makes no change. The declaration is its own small file, so the governance declarations stay valid:

```yaml
version: 1
server: https://auth.example.test
applications:
  - slug: app-one
    clientId: client-one
    redirectUri: https://app.example.test/callback
forwardAuth:
  - https://protected.example.test/
breakGlass:
  user: akadmin
  passwordRef: AUTHENTIK_BREAK_GLASS_PASSWORD
```

`applications` is required and lists each application's slug, client id and exact HTTPS callback. `forwardAuth` and `breakGlass` are optional. `passwordRef` names an environment variable, and the declaration never holds the password. The tool reads the whole declaration before it reads the variable or sends a request. `--timeout` is the deadline of each request, ten seconds by default. No request is retried.

- Health: `/-/health/live/` and `/-/health/ready/` must answer 200 or 204. A redirect, an error page or no answer is not healthy.
- Login flow: the redirect of `/flows/-/default/authentication/` names the live flow, and that flow's page must answer 200. The slug is derived and never hard-coded.
- Forward authentication: an anonymous request to each declared host must answer 302 to this server's authorization endpoint.
- Discovery: each application's document must answer 200 as JSON with an `issuer` equal to the declared issuer and an authorization endpoint, token endpoint and signing key set on the declared origin.
- Authorization: one real `response_type=code` request per application. It passes only when Authentik redirects to the login flow, or to the exact registered callback with a code and the original state. An `error` in the query or in the fragment fails, and so does any other answer. No redirect is followed.
- Break-glass: the password goes through the real flow executor, the way the browser submits it, and passing means Authentik moved past the password stage. The account name and the password are each submitted at most once, and no request leaves the declared origin. A second factor is never answered, because that would spend a printed code. When the flow has no second factor and logs the account in, the session must identify the account. A session that the check opened is ended through the invalidation flow; if it cannot be shown to be gone, the check fails. `recovery verify` walks the same flow and also answers the authenticator.
- A finding is a `FAIL` when the service answered about the thing checked, and `UNPROVEN` when the check could not run. Nothing unproven is reported healthy. Every request is a GET except the flow executor answers of the break-glass check. The output never contains the password, a cookie or a token.

#### Metrics store proofs

Both smoke commands accept the same optional `storeProofs` section, which asks a Prometheus-compatible metrics store questions that only the store can answer, such as whether the application's scrape target is up, whether a database exporter's credential works, or how many times the database refused a wrong credential. Nothing about the metrics is built in: the queries, thresholds and wording are the site's.

```yaml
storeProofs:
  store: https://metrics.example.test
  bearerRef: METRICS_STORE_BEARER
  queries:
    - name: app-scraped
      query: 'up{job="app"}'
      expect: "== 1"
      failure: the application is not scraped
    - name: wrong-credential-refused
      query: 'count(refused_logins)'
      expect: '> 0'
      failure: the database accepted the wrong credential
```

`store` is an HTTPS endpoint (plain HTTP only for a loopback address) with an optional base path, no credentials, query or fragment. `bearerRef` is optional and names the environment variable that holds a bearer credential; it is sent only to the store. Each query has a unique `name`, an instant `query`, an `expect` of one operator (`==`, `!=`, `>=`, `<=`, `>`, `<`) and a finite number (quote it, because a leading `>` is YAML syntax), and the `failure` text that the report adds when the proof fails. An absent section changes nothing. The whole section is validated before any credential is read or request is sent, and the questions are sent through the same read-only query client as `inventory metrics query`.

Every series that a query returns must satisfy the comparison. A query that returns no series proves nothing and is `UNPROVEN`; so is an answer that is not a vector or scalar of numbers, and `NaN` satisfies no comparison. A store that answers an error status, such as 401 for a wrong bearer, or does not answer within `--timeout` leaves the proof unproven, and once the store cannot be reached the remaining queries are reported unproven without being asked. An unset, placeholder or malformed bearer variable runs no proof. The output never contains the credential.

### Controller WebSocket sessions

`inventory websocket-session home-assistant --endpoint ws://localhost:8123/api/websocket` opens one Home Assistant controller session. Use `wss://` for TLS. For middleware use `inventory websocket-session truenas --endpoint wss://nas.example/api/current`. TLS uses Microsoft’s platform certificate chain and hostname checks. `--ca-bundle` selects a PEM file containing the controller’s trusted roots. `--timeout` sets the connection and per-command deadline in seconds, including time spent waiting for a matching response.

The controller exchanges UTF-8 JSON objects over standard input and output. Prefix each object with its four-byte unsigned big-endian byte length. Each complete local or remote message may contain up to 16 MiB. A successful connection writes `{"ok":true,"ready":true}`. Home Assistant requires `{"op":"authenticate","token":"..."}` before `{"op":"call","method":"get_config","params":{}}`. TrueNAS uses `{"op":"call","method":"system.version","params":[]}` and the site's native authentication methods. Replies contain `ok` and either `result` or `error`. A rejected application call allows another request on the same connection. Closing input or sending `{"op":"close"}` ends the session. Supply credentials over the inherited pipe and keep its contents private.

### Offline bundle verification

`inventory storage verify-bundle --archive bundle.tar.gz --manifest expected.json` compares a local, decrypted recovery archive with an independent UTF-8 manifest. A version 1 manifest records every expected regular file. A null value checks that the file exists. A 64-digit hexadecimal SHA-256 value also checks its contents.

```json
{"version":1,"files":{"restore/policy.json":null,"empty":"e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855"}}
```

Exit 0 means every expectation matched. Exit 1 means a file was missing, unexpected, changed or repeated. Exit 2 means the comparison could not be completed. Inputs are limited to 4 MiB of manifest JSON, 256 MiB each of compressed archive, expanded tar and cumulative regular-file content (including sparse holes), and 8192 manifest entries and physical tar headers. Regular file contents are streamed in memory. Links, special files, conflicting directory paths and incomplete transport are refused.

Add `--report-members` to receive a JSON array in ordinal path order on standard output. Each row has a `name` and a `verdict` of `ok`, `MISSING`, `CHANGED` or `UNEXPECTED`. A repeated regular path returns an empty array with exit 1. Incomplete comparisons return exit 2 with an empty standard output. The default comparison discloses no names, digests or payload bytes.

The operator accepts descriptive global POSIX headers and GNU PAX 1.0 sparse regular files. Unsupported GNU PAX sparse formats and unproven global fields that affect member interpretation return exit 2.

## Verify certificates, listeners and links

`inventory endpoints certificates|listeners|links verify --site endpoints.yml [--timeout 10]` proves from where the tool runs what a site says about its TLS endpoints, its ports and its published links. Every command is read-only: a TLS handshake that sends no application data, a TCP connection that sends nothing, and plain GET requests. Nothing is retried, and the checks run one after another. One declaration holds three optional sections, and the file is validated completely before any file it references is read or any connection is made. A command whose section is absent fails, because nothing was proven. The declaration holds no credential. Files it references are repository-relative paths under the declaration's directory, at most 1 MiB, and symbolic links are not followed.

```yaml
version: 1
certificates:
  minDays: 21          # fail below this many whole days left
  warnDays: 45         # optional: pass with a WARNING below this many days
  trust: pki/ca.pem    # optional PEM bundle; the system store when absent
  endpoints:
    - host: 10.0.0.5   # what to connect to
      port: 443
      name: app.example.test   # sent as the server name and required in the certificate
      renewerLog:              # optional: judge the renewer's recent log
        file: logs/renewer.log
        decisions: [renewed, "not due"]       # fragments of a line that shows the renewer decided
        errors: [not found, permission denied]   # fragments of a line that shows it failed
listeners:
  address: 10.0.0.5
  open: [22, 443]      # must accept a connection
  closed: [5432]       # must not accept one
  census:              # optional: the host's own listing of its sockets
    file: census/ss.txt          # output of `ss -H -ltn`, or `netstat -an -p tcp`
    format: ss                   # ss | netstat
    reach: true                  # also connect to each census port from here
    declared: ["10.0.0.5:9100"]  # sockets the deployment declares
    expected:                    # reachable listeners that are not declared, each with a reason
      - port: 22
        reason: remote shell
    expectedV6:                  # the same for a globally routable IPv6 socket
      - port: 443
        reason: public web
    switched:                    # present or absent is both correct; a port or low-high range
      - port: 20000-20010
        reason: only while the file service runs here
    edgeAttested: 2026-03-01     # optional: when the edge firewall was last measured from outside
    tailnet: ["100.64.0.0/10", "fd7a:115c:a1e0::/48"]   # optional, these are the defaults
links:
  domain: example.test
  maxHops: 12          # default 12
  trust: pki/ca.pem    # optional, as above
  items:
    - url: https://app.example.test/
      label: app tile    # optional
      status: 200        # optional: the first answer's status
      redirectTo: https://app.example.test/login   # optional: where the first answer redirects
      marker: Welcome    # optional: text the first answer's body must contain
      address: 192.0.2.10   # optional: connect to this IP address instead of resolving the name (a forced-address probe of an ingress); the TLS name, SNI and Host header stay the link's own
```

- Certificates: the endpoint's certificate is read from one handshake. Whole days left (rounded down) below `minDays` fail, and the dates and days left are always printed; `warnDays` only warns. The certificate must cover `name`, and its chain must validate against the declared bundle or, without one, the system store; a chain from an undeclared issuer fails and says so. An expired certificate fails on its days and not on its chain, so each fault names one check. An endpoint that does not answer or does not speak TLS is unreachable and its certificate `UNPROVEN`, never skipped.
- Renewer log: a renewal job that crash-loops looks healthy from outside, and the certificate on disk keeps working until it expires. The last 200 lines of the declared log must hold a line with one of the declared `decisions` fragments (issued, renewed or not due) that no line with an `errors` fragment follows; both lists are required, because what a renewer writes is the site's own; an empty log, an error after the last decision and no decision at all are three distinct failures. A log that cannot be read leaves the renewer unproven.
- Listeners: an `open` port must accept a connection and a `closed` port must not. A refusal is told apart from a missing answer, because a firewall that drops is not a port that is not listening: a closed port that does not answer passes with a note that it is filtered, and an open port that does not answer fails. Any other network failure leaves the port unproven and failed.
- Census: with a `census` the host's own listing is judged. Loopback and tailnet sockets are skipped, a socket reachable from the segment must be in `declared` or `expected` (or `switched`), and an `expected` entry that nothing listens on is `stale`, because an allow-list that outlives its service forgives whatever binds that number next. A socket on `::` or a global IPv6 address is judged only against `expectedV6`, and it is always reported with when the edge was last attested. With `reach: true` the tool also connects to each census port, and a port that the census says is pinned to loopback or the tailnet but answers is `unpinned`. A segment port that does not answer is not a finding. An unreadable census exits 2.
- Links: each link, and every redirect hop of it, must be a DNS name inside `domain` and never an IP address, because a wildcard certificate never covers an address. Redirects are inspected one GET at a time and never followed by the client; a chain longer than `maxHops` fails. A 4xx or 5xx answer carries no redirect to leave on and passes this check unless a `status` is declared. `status`, `redirectTo` and `marker` apply to the first answer, so an ingress error page that answers 200 does not read as the service. Links that differ only by a trailing slash are requested once.
- Forced address: a link with `address` connects there for its first request and for every redirect hop that stays on the same host, while certificate validation, SNI and the `Host` header keep the link's name. This proves an ingress that DNS does not yet point at, or that is reached by another route, without editing a hosts file. The address must be a literal IPv4 or IPv6 address without a scope, and the printed verdict names it.

## Check access policy, app configuration and snapshot tasks

Four commands judge what a site publishes and what it has configured against what it declares. They read files only: no network, no credential, no process. Each exits 0 when everything was proven, 1 when anything failed and 2 when an input cannot be trusted. The product, the names of the apps and the layout of the site's own files are site data, so the declaration names them and none is built in. Output carries paths of values and verdicts, never a configuration value. An address or a bind is printed only when it is an IP address, `*` or `localhost` with an optional port; a value read from a name that looks like a credential (it contains `password`, `secret`, `token`, `credential`, `private`, `auth` or `key`) is never printed.

Observed inputs are JSON written by the site's own adapter, in the shapes below. Declarations are version 1 YAML read up to 256 KiB, validated completely before any other file is read, with exact known names. Files that a declaration references are relative paths below its directory, at most 1 MiB, and symbolic links are not followed. Files named on the command line are at most 8 MiB and are not read through a symbolic link.

### Apps: `inventory access-policy apps verify --site apps-policy.yml`

```yaml
version: 1
observed: observed/apps.json     # the observation below
schema:                          # how the observed values spell their bind settings
  addresses: host_ips            # the list of addresses a port publishes on
  mode: bind_mode                # the sibling setting that says whether the port is exposed
  exposed: exposed               # its value that means "published by design": no entry required
  hostNetwork: host_network      # true when the app binds the host's interfaces directly
  path: path                     # a host path that the app binds
serviceTypes:                    # the site's vocabulary, and what each type must state
  browser: published-or-reason   # publishedAs (the name that serves it) or a reason
  direct_protocol: reason        # a reason why it is not behind the ingress
  metrics_scrape: none
references: {coverage: rule-10, tier: rule-13, placement: rule-20}   # optional, appended to messages
dataRoot: /srv/appdata           # optional: where an app's own data lives
tiers: [1, 2, 3, 4]              # optional: allowed resilience tiers
resilienceTier: {web: 1}         # the tier of each app
placements: {appliance: free, pool_data: pinned, movable: travels, standby: moved}   # name: free | travels | pinned | moved
placement: {web: movable}        # the placement of each app
policy:
  web_ui:
    app: web
    path: [network, web_port, host_ips]    # names and whole numbers into the app's values
    expect: ["0.0.0.0"]
    type: browser
    publishedAs: web.example.test
    remoteHumanAccess: vpn_only
    publicIngress: disabled
  probe_scrape:                  # an app on the host network is covered by a pin instead of a path
    app: probe
    type: metrics_scrape
    pinnedBy: {file: compose/probe.yaml, arg: --web.listen-address, expected: "192.0.2.5:9100"}   # or env: NAME
```

The observation is `{"version": 1, "apps": [{"name", "values", "active"}], "standbyStacks": [...], "standbyExposed": [...], "replicationPrimaries": [...]}`. `values` is the app's configuration as an object, `active` (default true) says whether the site actively runs the app, and the three lists are optional names that the placement crosscheck reads.

- Declared but not observed: each policy entry must state its type and what the type requires, name an observed app, and match. An app with published addresses compares the list at `path` with `expect` exactly, and fails with the place where the path stops (`missing key at`, `expected list at`, `list index out of range at`, `expected mapping at`). An app on the host network publishes nothing, so a `path` would be a green check over an unpinned listener and is refused; it declares `pinnedBy` instead, and the pin is read back out of the named file. The file is YAML in the compose layout: `arg` is looked up in every service's `command` list, and every `--flag=value` must equal `expected` (a repeated flag opens a second socket beside the pin, so it fails whatever the order), while `env` is looked up in the services' `environment` mappings, the last one winning. A pin that names both, names neither, is empty, is a wildcard (`[::]`, `::`, `0.0.0.0` or `*` anywhere in it) or names a file that is missing fails. A listener that must answer on every address says so with `everyAddressReason` and a reason that is not blank.
- Observed but not declared: every address list in any app's values whose sibling mode is not the exposed value must be the `path` of some entry for that app. A list with no mode fails closed as published, because an empty list binds every address. Every app on the host network must be named by an entry that has `pinnedBy`, so that deleting its ports cannot delete the guard.
- Tiers: with `tiers` declared, every observed app must have one of the allowed values (compared as written, so `"1"` is not `1`).
- Placement: with `placements` declared, every observed app must have a known placement. A `travels` placement fails when the app binds a path outside `dataRoot` (a path that only shares the prefix is outside), and a `pinned` placement fails when it binds none, because a pin nothing binds is a claim and not a constraint. The crosscheck walks the declared placements, so a service that has moved and left the active apps is still seen: a `moved` placement needs the service to be inactive, in `standbyStacks` and in `standbyExposed`, and not in `replicationPrimaries` (moving a replication primary reverses the stream); any other placement needs the service to be an active app. A second standby stack is not evidence of a move.
- An empty `policy` is refused rather than passing vacuously.

### Standby host: `inventory access-policy standby verify --site standby-policy.yml`

```yaml
version: 1
observed: observed/standby.json
serviceTypes: {browser: published-or-reason, direct_protocol: reason, metrics_scrape: none}
tlsModes: [own, none]            # the values an entry's tls may take
bindKeys: {suffix: _BIND, numbered: true}    # which names in a stack's environment hold a published bind
policy:
  proxy_https:
    stack: proxy                 # the bind is read from the stack's environment ...
    envKey: PROXY_HTTPS_BIND
    expectBind: "192.0.2.9:443"
    type: browser
    publishedAs: proxy.example.test
    tls: own
    remoteHumanAccess: vpn_only
    publicIngress: disabled
  node:
    variable: node_bind          # ... or from a host variable ...
  daemon:
    file: launchd/daemon.plist   # ... or from a LaunchDaemon template
    listenFlag: --listen
```

The observation is `{"version": 1, "stacks": [{"name", "env"}], "variables": {...}}`. Each entry must state a known type, a known `tls`, `remoteHumanAccess` and `publicIngress`, and what its type requires; then its bind is compared with `expectBind`, where a bare `:8000` means `0.0.0.0:8000`. A template with no `listenFlag` argument keeps the daemon's own default and is trusted for the declaration, but adding or changing the flag without updating the declaration fails. In the other direction every bind in a stack's environment whose name matches `bindKeys` must be the `stack` and `envKey` of an entry. An empty `policy` is refused.

### App configuration: `inventory app-config plan|verify --desired desired.json --current live.json [--paths paths.json]`

Compares the configuration that is desired for an app with the live one. The live document holds values that the desired one never sets, so `--paths` (a JSON list of paths, each a list of names and whole numbers) picks out what is compared; without it the whole documents are compared. `plan` prints one JSON document (`mode`, `equal`, `comparisons` with `path`, `pathString`, `equal` and, for a path that leads nowhere, `desiredError` or `currentError`, and `differingPaths`) and exits 0, so that a caller can decide what to apply. `verify` prints a line for each path and exits 1 when any path differs or is missing on either side. No value is printed by either.

### Snapshot tasks: `inventory storage snapshots plan|verify --input tasks.json`

Decides which periodic snapshot tasks truly need changing. A configuration module that reports a change on every run for a non-recursive task leaves a lane permanently dirty and breaks the zero-change replay gate, so the comparison happens here. The input is `{"desired": [...], "live": [...]}` (or `-` for standard input); a task is matched on its dataset together with its naming schema (`name_format` on the desired side, `naming_schema` on the live side). The desired fields `recursive`, `lifetime_value`, `lifetime_unit`, `enabled` (default true) and the optional `minute`, `hour`, `day`, `month` and `weekday` are compared with the live `recursive`, `lifetime_value`, `lifetime_unit`, `enabled` and `schedule.minute|hour|dom|month|dow`; the unit is compared singular and in upper case (`days` equals `DAY`), and schedule values as text. `plan` prints `{"actions": [...], "changes_needed": [...]}` with `create`, `update` or `noop` for each desired task and the fields that differ, and exits 0; `verify` prints a line for each task and exits 1 when any task needs a change.

### Pool plan: `inventory storage pools plan --input plan.json`

Decides the one safe action for a declared storage pool: `none`, `import` or `create`, or a refusal. It makes no network call and changes nothing; the site's own automation collects the observations, passes them as JSON (`--input -` reads standard input) and acts on the answer. The input is a version 1 document in neutral form, not the appliance's raw listings, so the caller maps the appliance fields it reads:

```json
{
  "version": 1,
  "pool": {"name": "archive", "guid": "9187", "recreate": false,
           "topology": {"data": [{"type": "mirror", "disks": [
             {"id": "bay-a", "serial": "serial-a", "model": "small", "device": "sda", "subsystem": "scsi"},
             {"id": "bay-b", "serial": "serial-b"}]}]}},
  "disks": [{"id": "bay-a", "device": "sda", "serial": "serial-a", "system": false, "pool": null, "model": "small", "subsystem": "scsi"}],
  "pools": [{"name": "archive", "guid": "9187", "vdevs": {"data": [{"type": "mirror", "disks": ["sda", "sdb"]}]}}],
  "importable": [{"name": "archive", "guid": "9187", "disks": ["sda", "sdb"]}]
}
```

`pool.guid` (an unsigned decimal number as text or as a JSON integer) is the identity of the pool the site knows; it is optional. `pool.recreate` (default false) states that the pool with that identity is gone on purpose. The topology names `data` (required) and optionally `cache`, `log`, `special` and `dedup`; the vdev types are `stripe` (one disk), `mirror` (two or more), `raidz1` (two or more), `raidz2` (three or more) and `raidz3` (four or more), with `data` allowing all, `cache` only `stripe`, and `log`, `special` and `dedup` `stripe` or `mirror`. Each declared disk needs its `id` and `serial`; `model`, `device` and `subsystem` are compared when given. Every observed disk reports `id`, `device` (with or without `/dev/`), `serial`, `system` (true for boot or system data) and `pool` (the pool it belongs to or carries a label of, or an explicit `null` for a blank disk); `model` and `subsystem` are optional. Each imported pool reports `name`, `guid` and `vdevs` by class with the `type` and whole-disk `disks` of every vdev. Each importable pool reports `name`, `guid` and the `disks` it sits on. `pools`, `importable` and `disks` must be present, because a missing observation must not read as an empty one. Unknown members are refused everywhere.

The output is one JSON line: `version`, `pool`, `action`, `reason`, `guid` (for `none` and `import`) and `topology`, which lists all five classes in a fixed order and each vdev's disks as `id`, `device` and `serial` in declaration order. A `create` carries the exact disks to write; the site translates the lower-case vdev types to its appliance. A refusal prints `Invalid pool plan input: <reason>` to standard error, prints nothing to standard output and exits 2.

The decision: an imported pool of the declared name needs nothing when its GUID equals the declared one (if declared) and its vdev types and members equal the declaration, in any order; any other difference is refused. A pool that exists only as an importable pool is imported, and only when the declaration names its GUID, an importable pool with that name and GUID exists, and it sits on exactly the declared disks. Otherwise the pool is created, only when every declared disk is blank (`pool` null). A declared `guid` with no imported or importable pool is refused unless `recreate` is true, because an identity that vanished is more often a missing disk or a failed discovery than a rebuild.

Refused in every case: a declared disk that is not observed, whose serial, model, device or subsystem differs from the declaration, whose serial more than one observed disk reports, that holds system data, that belongs to or carries the label of another pool, or that is a member of another imported or importable pool; a disk used twice in the topology; repeated observed disk identifiers, devices, pool names, GUIDs or member devices; a declared GUID held by a pool with another name; a pool that is both imported and importable; an unknown allocation class or vdev type or a vdev with too few disks; and any missing, unknown or mistyped member. Whenever a pool of the name or GUID is imported or importable, a create is never planned.

Example task in a site's Ansible role:

```yaml
- name: Plan the pool
  ansible.builtin.command: inventory storage pools plan --input -
  args:
    stdin: "{{ pool_plan_input | to_json }}"
  register: pool_plan
  changed_when: false
- ansible.builtin.set_fact:
    pool_action: "{{ (pool_plan.stdout | from_json).action }}"
```

## PostgreSQL TLS identity

`inventory postgres tls mint --site pg.yml --output <dir> [--rotate]` mints the TLS identity that a PostgreSQL primary serves and a standby pins, and `inventory postgres tls verify --site pg.yml --material <dir>` proves, read-only, that the two files of one are still one identity. The identity is one P-256 key and one self-signed certificate over it (SHA-256 signature, a random serial, no authority, no client certificate), written as `server.crt` and `server.key`, which are the names PostgreSQL's `ssl_cert_file` and `ssl_key_file` default to. The declaration holds no key material and no credential.

```yaml
version: 1
subject: pg-primary            # the certificate's common name (letters, digits, - _ .; at most 64)
names:                         # subject alternative names: one to sixteen DNS names or canonical IP addresses
  - 192.0.2.34                 # what a client with sslmode=verify-full dials
  - db.example.test
days: 3650                     # 1 to 3650; counted from the moment of minting
```

- Mint: the declaration is validated first. Without `--rotate` the command refuses, exits 2 and touches nothing when `server.crt` or `server.key` already exists, because replacing the pair strands every standby that pins the old certificate until it is re-seeded. With `--rotate` both halves are replaced. The pair is generated in memory and checked there (the certificate's public key must be the key's) before anything is written; then the certificate is written first and the private key last, each atomically and owner-only on Unix (the directory is created owner-only too), and the written files are proven by the same checks as `verify`. The files are not encrypted: encrypting or staging them is left to the site. Nothing printed holds key material or a path.
- Verify: `server.key` and `server.crt` must both be present, non-empty and readable (a missing half is named: a half-entered pair strands every standby), symbolic links are not followed, and files are at most 1 MiB. On Unix the key must be owner-only. The certificate's public key must be the private key's (EC or RSA, unencrypted PEM). Then the validity window, every declared name in the subject alternative name, and that the certificate verifies under its own key and validates as its own pinned root, as a standby that uses it as `sslrootcert` does. A failed match ends the run, because nothing else can then be claimed.
- Exit codes: 0 when everything was proven, 1 for a failed check or a mint that did not complete, 2 for a refusal or an invalid declaration.

## Container image pins, published images and parity

`inventory images pins verify|update`, `images published verify` and `images parity verify` check the image references and Compose stacks of a site from a private versioned declaration (`--site images.yml [--timeout 15]`). The declaration holds three optional sections and no credential; a command whose section is absent fails, because nothing was proven. The whole file is validated before any file it references is read or any registry is asked. Files are repository-relative paths under the declaration's directory, at most 1 MiB each, and symbolic links are never followed. The tool does not run docker or podman: it reads files and speaks the OCI distribution API over HTTP.

```yaml
version: 1
pins:
  exceptions:                    # optional: repositories whose tags carry no exact leading version, each with its reason
    - repository: ghcr.io/example/postgres
      reason: one tag per base major and extension versions
  sources:
    - kind: compose              # the image of each service in one Compose file
      file: compose/app/compose.yaml
    - kind: composeTree          # every file of that name below a directory (default name: compose.yaml)
      directory: compose
    - kind: catalog              # every mapping that holds a repository and a tag; the digest rides on the tag
      file: inventory/apps.yml
      repositoryKey: repository  # optional, these are the defaults
      tagKey: tag
    - kind: variables            # top-level variables named <prefix>...<suffix>
      file: inventory/vars.yml
      prefix: standby_
      suffix: image              # optional, default image
    - kind: containerfile        # the image of each FROM line
      file: tools/Containerfile
published:
  file: tools/published-images.yml   # images: [{repository, tag, digest, ...}]
parity:
  composeRoot: compose           # every subdirectory is a stack with compose.yaml and .env.example
  stopGraceSeconds: {postgres: 60, valkey: 20}   # the shortest stop_grace_period of an image, by the last segment of its repository; {} for none
  dataRootVariable: DATA_ROOT    # mounts must be ${DATA_ROOT}/..., documented relative paths, or the read-only /:/host
  catalog:                       # optional: the site's own catalog says each counterpart's PostgreSQL major
    file: inventory/apps.yml
    list: apps                   # top-level key of the sequence of apps
    name: name                   # optional key holding an app's name, default name
    sections: values             # key of the app mapping whose values are searched
    selector: db_version_hint    # key of a section whose scalar holds the major, as its first run of 1 to 4 digits
    stackSuffix: -standby        # optional: a suffix of the stack directory that the app name lacks
  configOnly:                    # optional: directories that hold configuration and no stack, each with its reason
    - name: gatus
      reason: catalog app, no standby stack
```

- Pin rule: a reference is pinned when it names an exact version tag and a lowercase `sha256:` digest of 64 hexadecimal digits. A tag without a digest, a digest without a tag, a floating tag (`latest`, `main`, `master`, `stable`, `edge`, `develop`), a bare major (`17`), a suffix with no version (`trixie`), a base-OS version in place of the software's (`9-alpine3.22`) and a tag built from a variable all fail, also beside a valid digest. The leading version component needs a dot (`18.4-alpine`, `v0.20.1`); a repository listed under `exceptions`, with its reason, needs a dotted version anywhere in the tag.
- `pins verify` asks each tag once for the digest it serves and prints `OK`; `FAIL` with `TAG`, `UNPINNED` (naming the served digest), `DRIFT` (naming both digests) or `GONE` (the registry answered 404 or 410); or `UNPROVEN` with `DENIED` (it answered 401 or 403: the anonymous reader may not see the repository, which says nothing about the tag), `UNREACHABLE` or `UNUSABLE` (a success without a digest, or any other status). `--offline` judges only the rule and conflicts and opens no connection. One image (repository and tag) that carries different digests in different places fails with `CONFLICT`, naming each place, even when each place is well formed alone. A walk that finds no reference, an empty tree and an unreadable source are `UNPROVEN` instead of passing quietly.
- `pins update` is the only command that writes. It rewrites only the value of a reference in place (comments, ordering, quotes, line endings and a byte order mark stay, and the file keeps its permissions), writes the served digest for a reference that has none, never moves a tag, refuses a tag that is not an exact version, and refuses to overwrite a digest that differs (`DRIFT`) unless `--adopt-drift` is given after someone has looked. A file that changed since it was read is not overwritten.
- The registry read is anonymous and a read only: `GET /v2/` to find out whether a bearer token is wanted, `GET` of the realm named by the `WWW-Authenticate` challenge with a pull scope, then `HEAD` of the manifest by tag. The `Accept` header names the index media types first, because without them a registry may answer with a per-architecture manifest whose digest is not what a pull of the tag resolves. The digest comes from `Docker-Content-Digest`, or from the (possibly weak) `ETag`, and must be a full `sha256:`; a success without one is `UNUSABLE`, never an empty match. Each request has its own `--timeout` (default 15 seconds), follows no redirect, and reads a bounded body (64 KiB for a token). A token realm must be `https` (`http` only on a loopback address) and carry no credential. Names are validated against the distribution grammar before any request. A token is never printed. A name without a host is Docker Hub, read from `registry-1.docker.io` under `library/`. A loopback registry is read over plain HTTP.
- `published verify` re-reads the registry for each image of a record file and fails with `DRIFT` (both digests) or `GONE`, because a registry without immutable tags can replace what a tag serves without a word. `DENIED` (the anonymous reader may not see the repository), `UNREACHABLE` and `UNUSABLE` are `UNPROVEN`: they neither confirm nor refute the recorded digest. A record that cannot be read or lists no image is `UNPROVEN`.
- `parity verify` contacts nothing. Per stack: `compose.yaml` and `.env.example` exist (a directory without `compose.yaml` fails unless it is under `configOnly`); no top-level named volumes; no `build:`; every service has an image whose tag is not floating (a digest alone passes); every mount is `${dataRootVariable}/...`, a path that `.env.example` documents as relative or below the data root, or `/:/host:ro`; a PostgreSQL major equals the counterpart's in the declared catalog (an app whose selector holds no number fails by name); an image named in `stopGraceSeconds` (matched by the last path segment of the image) declares a `stop_grace_period` of at least the declared seconds in a duration Compose reads, and declares no `stop_signal`. Comments, ordering and every `environment` value are not read; mount sources and example values are never resolved into the output.
- YAML the in-house reader cannot read is reported by name, not worked around: an explicit tag (such as Compose's `!reset`), a merge key (`<<`) and a file with more than one document each fail that file. Anchors and aliases are read (a reference used through an alias is rewritten where the anchor is written).

## Authoritative secondary DNS

`inventory dns-transfer describe --site pair.yaml` validates the version 1 pairing declaration before the site opens its referenced files. The declaration names repository-relative `records` and `secrets` paths and distinct `primary` and `secondary` entries with `api`, `address`, `user`, and `passwordRef`. The `transfer` entry supplies `keyName` and `secretRef`. The JSON result contains those validated fields and the three separate credential references.

A Technitium v15 primary and secondary can replicate the declared zones over TCP on port 53. Provide distinct administration credentials in `DNS_TRANSFER_PRIMARY_PASSWORD` and `DNS_TRANSFER_SECONDARY_PASSWORD`. Provide the site's raw TSIG secret in `DNS_TRANSFER_TSIG_SECRET`. The operator encodes it for the native HMAC-SHA256 setting. BIND `dig` must be available on the controller.

```sh
inventory dns-transfer verify --records records.yml --primary-api https://primary.workshop.test --secondary-api https://secondary.workshop.test --primary-address 192.0.2.10 --secondary-address 192.0.2.12 --key-name workshop-transfer --primary-user dns-transfer --secondary-user dns-transfer
```

Use `apply` with the same arguments to converge the transfer key, primary transfer and NOTIFY settings, and the secondary's source, transport and key. Verification requires matching administrative ownership, independent authoritative SOA serials and the declared A, TXT and SRV records on both listeners. A prior NOTIFY failure produces a warning when the data are current. A failed operation can be retried after the identified problem is resolved. Both commands return nonzero when verification fails.

## Technitium accounts and least privilege

No command has a built-in account name. `dns-records plan|verify|apply` requires `--user`, `dns-transfer verify|apply` requires `--primary-user` and `--secondary-user`, and every declaration-driven command (`technitium adblock`, `technitium dhcp`, `technitium metrics-token`, `technitium admin-password`, `dns-records recovery`) names its account in the declaration's `admin.username`. Use one dedicated account per command family and never the built-in administrator.

Every command except `metrics-token` and `admin-password` signs in with `includeInfo=true`, reads the `info.permissions.Administration` entry of the login response and refuses an account that holds any Administration right (View, Modify or Delete), or one whose login does not report permissions, before it sends any other request. The refusal exits with code 2 and prints `Refused before any change: DNS account '<name>' holds Administration permission (View, Modify, Delete). This command never needs it. Sign in with a dedicated account that has no Administration permission.` It never prints the password or the session token. Create the account in the console under Administration, Users, and grant only the rights below (Technitium documents them per call in its `APIDOCS.md`: <https://github.com/TechnitiumSoftware/DnsServer/blob/master/APIDOCS.md>). Grant per-zone rights under Zones, then the zone's Permissions.

Each right below was confirmed against a live Technitium server (digest-pinned image): the command ran with exactly these rights, then once more for every right withheld on its own, and each withholding made it fail or report a different result. Rights that are absent from a row were not demanded by any call the command makes. A new account belongs to the built-in Everyone group, which by default grants View on the Dashboard, Zones, Cache, Allowed, Blocked, Apps, DnsClient, DhcpServer and Logs sections; rights add up, so a user entry of "no View" does not take that View away. Settings and Administration have no Everyone entry. The listed View rights are what the calls demand, whether the account holds them directly or through Everyone.

| Command | Section rights to grant | Per-zone rights on each declared zone | Leave out |
| --- | --- | --- | --- |
| `dns-records plan`, `verify` | Zones: View | View (without it the server hides the zone; every verb then refuses with exit 2 rather than planning to create it) | Everything else, including Zones Modify |
| `dns-records apply` | Zones: View, plus Modify only when a declared zone does not exist yet (the account then holds the rights of the zone it creates) | View, Modify | Administration, Settings |
| `dns-records recovery plan`, `verify` | Zones: View | View on the override child zone | Everything else |
| `dns-records recovery apply` | Zones: View, plus Modify only when the override child zone does not exist yet | View, Modify on an existing child zone | Administration, Settings |
| `dns-transfer verify` | Both servers: Settings: View; Zones: View, Modify (Technitium requires Zones Modify even for `zones/options/get`) | View, on both servers | Administration, Settings Modify |
| `dns-transfer apply` | Both servers: Settings: View, Modify; Zones: View, Modify | Primary: View, Delete (`zones/options/set` requires Zone Delete; Zone Modify is not demanded). Secondary: none when apply creates the zone, because its creator holds the rights; View, Delete when the secondary zone already exists | Administration |
| `adblock plan` | Settings: View; Dashboard: View; Allowed: View; Blocked: View | | Administration, DnsClient, every Modify and Delete |
| `adblock verify` | The `plan` rights, plus DnsClient: View | | Administration, every Modify and Delete |
| `adblock apply` | The `verify` rights, plus Settings: Modify; Allowed: Modify; Blocked: Modify | | Administration |
| `dhcp plan`, `verify` | DhcpServer: View | | Administration, Modify |
| `dhcp apply` | DhcpServer: View, Modify | | Administration |
| `admin-password` | None. `user/changePassword` documents `PERMISSIONS: None` and changes the signed-in account's own password | | Administration (the command signs in with `includeInfo=false` and applies no refusal) |

### Granting rights without removing other accounts

Technitium's `admin/permissions/set` replaces the whole user list of the section it names, and `zones/permissions/set` replaces the whole user list of the zone. Granting a right to one account therefore removes every other account's entry for that section or zone, and so does a console or script that sets only the new account. Always read the current list first, then set the full list:

1. Read: `GET /api/admin/permissions/get?section=<Section>&includeUsersAndGroups=true` (or `/api/zones/permissions/get?zone=<zone>&includeUsersAndGroups=true`). It needs Administration: View (Zones: Modify and Zone: View for a zone).
2. Build the new `userPermissions` value from every row of `userPermissions` in that answer, as `user|view|modify|delete` rows joined by `|` (`user1|true|false|false|user2|true|true|false`), and add or change only the row of the account you grant.
3. Set it once with that full value. Omitting `groupPermissions` keeps the section's groups as they are; give the full group list too only when you intend to change it.
4. Read the section again and confirm that every earlier account is still listed.

Two commands need an administrator because Technitium itself requires it, and they apply no refusal. They still name their account explicitly. `metrics-token mint` creates a user (Administration: Modify), sets its Dashboard permission and later deletes sessions and a failed user (Administration: Delete). It then proves the minted token is view-only. Run it with a short-lived administrator and never keep that account's credential in a service's environment.

## Technitium blocking policy

`inventory technitium adblock plan|verify|apply --site adblock.yml` reconciles a Technitium v15 server's ad-blocking settings with a private declaration. The declaration is validated in full before the administrator credential is read or the server is contacted.

```yaml
version: 1
endpoint: https://dns-admin.example.test
admin:
  username: dns-adblock
  passwordRef: TECHNITIUM_ADMIN_PASSWORD
mode: enforce
blocking:
  enabled: true
  type: AnyAddress
  blocklistUrls: [https://lists.example.test/ads.txt]
  bypass: [192.0.2.99]
  allow: [media.example.test]
  block: [tracker.example.test]
  probe: ads.example.test
prerequisites:
  - Review the verify output
```

Every key is required and lists may be empty (`[]`). `mode` is `enforce` or `design_only`. `type` is a native blocking type: `AnyAddress`, `NxDomain` or `CustomAddress`. `allow` and `block` hold DNS names; the two lists must not overlap. `probe` is a name that the declared block lists contain and that the server would otherwise resolve; use a name that the upstream resolvers answer, because a name that never resolves proves nothing. `passwordRef` names the environment variable that holds the administrator password. URLs, bypass entries and names are comma-free, so no entry can split into several. Plain `http` endpoints send the password unencrypted; prefer `https`.

`plan` and `verify` only read. `plan` lists each change that `apply` would make, and exits 0 when the read succeeded. `verify` fails on any of these:

- A block-list URL or bypass entry that the declaration does not name. This is drift in every posture.
- With `enabled: true`: blocking off, a different blocking type, or a missing URL, bypass entry, allow name or block name.
- Blocking on with no block-list domain loaded. The report separates a URL that never produced a list from a download cycle that loaded nothing.
- A declared allow name that does not resolve through the server, or answers only the `0.0.0.0` or `::` sinkhole.
- Blocking declared and loaded, yet the `probe` still resolves normally.

With `enabled: false` the declared URLs, names and bypass entries are informational and only undeclared URLs or bypass entries fail verification.

`apply` refuses a `design_only` declaration with exit code 2 and prints `prerequisites`, before it reads a credential. In `enforce` mode it adds missing allowed and blocked names and never removes an undeclared one. It sets the blocking flag, type, URL list and bypass list from the declaration, which replaces the server's own lists, so an undeclared URL or bypass entry is removed. It then forces a block-list download when blocking is declared with URLs and the settings changed or no list is loaded, and waits up to three minutes for the domains to load. It reads everything again and succeeds only when the independent readback shows no drift and the resolution proof holds. To roll back, set `enabled: false`, `blocklistUrls: []` and `bypass: []` and run `apply` again. A failed run can be repeated.

Output is JSON with names, counts and response codes. It never contains the administrator password, a session, a resolved address, or the query part of a block-list URL, which is replaced by `?<query omitted>`.

## Technitium metrics token

`inventory technitium metrics-token mint|verify --site metrics.yml` creates and checks the read-only API token that a metrics scrape presents. A Technitium API token never expires and carries every right of its user, so the token is minted under a dedicated user that holds Dashboard view only.

```yaml
version: 1
endpoint: https://dns-admin.example.test
admin:
  username: dns-admin
  passwordRef: TECHNITIUM_ADMIN_PASSWORD
metrics:
  user: metrics
  tokenName: scrape
```

The dedicated user is lowercase letters, digits, `.`, `_` or `-`, and can never be the administrator. `mint --output metrics.token` logs in as the administrator, refuses an existing user of that name, creates the user with a random password that is never kept, grants it Dashboard view only, and creates the token. The token is kept only after it reads `/api/dashboard/metrics/text` with a nonempty text body and is refused on `/api/settings/get` and `/api/admin/users/list`. Only an explicit access-denied answer counts as a refusal, so a timeout, a server error or an unrecognised reply fails the run. When any step fails, the token is revoked and the user that this run created is deleted, so a retry starts clean. A cleanup that cannot finish is reported with the user to remove in the console.

The token is delivered only to the owner-only file named by `--output` or to the key named by `--store` (see the section on the site's encrypted store). The file must not exist, its directory must, and an existing file is never replaced. The token never appears on standard output, standard error or in a URL.

`verify` checks a stored token without any administrator access. It reads the token from the environment variable named by `--token-env`, which defaults to `TECHNITIUM_METRICS_TOKEN`, and applies the same two proofs. A token that cannot read metrics or can reach Settings or Administration fails.

## Technitium DHCP scope

`inventory technitium dhcp summary|plan|verify|apply --site dhcp.yml` reconciles one DHCP scope and its reserved leases on a Technitium v15 server with a private declaration. The declaration is validated in full before the administrator credential is read or the server is contacted.

```yaml
version: 1
endpoint: https://dns-admin.example.test
admin:
  username: dns-dhcp
  passwordRef: TECHNITIUM_ADMIN_PASSWORD
cutover: false
listener:
  hostNetwork: true
  publishedUdp67: false
scope:
  name: lan
  startingAddress: 192.0.2.100
  endingAddress: 192.0.2.199
  subnetMask: 255.255.255.0
  routerAddress: 192.0.2.1
  domainName: lan.example.test
  dnsServers: [192.0.2.53]
  leaseTimeDays: 2
  reservations:
    - {mac: "00:11:22:33:44:56", ip: 192.0.2.10, hostName: printer, comments: office}
```

`cutover`, `listener` and the scope keys `name`, `startingAddress`, `endingAddress`, `subnetMask`, `routerAddress`, `domainName` and `dnsServers` are required. `dnsUpdates` (default `false`), `leaseTimeDays` (default 1, at most 365), `allowOnlyReservedLeases` (default `false`) and `reservations` are optional, and a reservation may add `hostName` and `comments`. The declaration never advertises the server's own detected address (`useThisDnsServer` is always sent and compared as `false`), so name the resolvers in `dnsServers`. A reservation must not use a hardware address with the locally-administered bit set, because a device that randomises its address rotates it and the reservation silently stops matching. It must not sit inside the dynamic pool, and a hardware address or an address cannot be reserved twice.

Creating a Technitium scope builds it enabled, and that makes this server the network's DHCP server, so the declaration gates it. With `cutover: false` the scope must be absent: `verify` fails when it exists, and `apply` is refused with exit code 2 before any credential is read or request is sent. With `cutover: true` the `listener` section must state that clients can reach the server, either `hostNetwork: true` or `publishedUdp67: true`. The tool cannot observe this from the administration API, so the declaration states it, and `apply` is refused with exit code 2 when neither is true. Two DHCP servers on one segment race, so switch the other server off first.

`summary` prints the validated declaration and contacts nothing. `plan` and `verify` only read. `plan` lists each action `apply` would take and exits 0 when the read succeeded; `verify` fails on a missing or differing scope field, a missing or differing declared reservation, or a scope that exists before the cutover. `apply` creates the scope or updates only the fields the declaration owns, then adds each missing reservation with its own call. A changed reservation is one remove and one add for that hardware address, because the native API has no update call. It never sends the whole reservation list, which the native scope update would clear when empty. A reservation that is on the server but not declared is reported as unmanaged and is never removed; remove it in the administration console. Finally `apply` reads the scope again and succeeds only when the readback matches. The report is JSON with scope fields, addresses, hardware addresses and counts, and the scope's `enabled_as_reported` state as the API gives it. It never contains the password or a session.

## Technitium administrator password

`inventory technitium admin-password verify|apply --site password.yml` changes the password of the account that `admin.username` names, from a previous value to the declared one. The account signs in as itself and changes only its own password: Technitium's `user/changePassword` documents `PERMISSIONS: None`, so the account needs no section or zone right and the command applies no Administration refusal (it signs in with `includeInfo=false`). Name the account whose password must rotate: a dedicated service account, or the built-in administrator whose initial password must be replaced. It never changes another account's password. Technitium reads its initial password once, so redeploying an application never changes an existing password; the change needs the current one.

```yaml
version: 1
endpoint: https://dns-admin.example.test
admin:
  username: admin
  passwordRef: TECHNITIUM_ADMIN_PASSWORD
previous: [TECHNITIUM_ADMIN_PASSWORD_OLD]
```

`passwordRef` names the environment variable that holds the desired password. `previous` lists one or two environment variables that hold values the server may still have, tried in order; they must differ from `passwordRef` and from each other. Passwords are only ever read from the environment and sent in a form body, and are never printed.

`apply` first tries the desired value. When it authenticates nothing is sent and the run succeeds. Otherwise it tries each previous value that is set, differs from the desired one and is not empty, with at most two further login attempts. When none authenticates it refuses with exit code 2, changes nothing and does not guess further, because Technitium locks the account after repeated failures. Otherwise it changes the password with the value that worked, then requires that the desired value logs in and the replaced value no longer does. Every session is closed. `verify` only requires that the desired value authenticates and exits 1 when it does not. Output is one line that names no value.

## WebDAV collection readback

`inventory webdav verify --collection https://files.example/dav/ --account reader=DAV_READER_TOKEN` verifies an HTTPS WebDAV collection using the platform trust store. Supply the collection from the site's service settings and an app token through the named environment variable. Repeat `--account` for every account in the site's roster. The anonymous collection request must return 401 and the authenticated depth-zero PROPFIND must return 207 for each account.

The check conditionally creates two uniquely named XBEL files, moves the staged file over the reserved target and reads back the exact bytes for this run. A refused overwrite triggers one retry after deletion of the reserved target. Cleanup requests both names and checks that subsequent reads return 404. Any failed account, unexpected content or unverified cleanup produces a nonzero exit. The `--timeout` option bounds each request, including the response body and cleanup, in seconds.

## OpenCloud app tokens

`inventory opencloud token mint|revoke|verify --site opencloud.yml` manages the WebDAV app tokens of an OpenCloud server. A DAV client cannot run an OIDC flow, so each person authenticates with an app token, and an app token keeps working after the person is disabled in the identity provider until it expires. Use `inventory webdav verify` for the collection readback; these commands create and remove the tokens it consumes.

```yaml
version: 1
server: https://cloud.example.test/
admin:
  username: admin
  tokenRef: OPENCLOUD_ADMIN_APP_TOKEN
roster: [alice, bob]
expiry: 8760h
impersonation:
  enable:
    - [make, apply, IMPERSONATE=true]
    - [make, restart]
  disable:
    - [make, apply, IMPERSONATE=false]
    - [make, restart]
```

`tokenRef` names the environment variable that holds an app token of the administrator, created once by hand in the web interface; the declaration never holds it. `roster` lists the accounts `mint` may serve. `expiry` is required and is a whole number of minutes or hours. The server is HTTPS, or HTTP only on a loopback address. The whole declaration is validated before any credential is read, any command run or any request sent.

An administrator can create a token for another account only while the service runs with `AUTH_APP_ENABLE_IMPERSONATION` on, and while it is on, any administrator session can mint a token as any account. The declaration therefore carries the commands that turn it on and back off: each is a list of steps, every step a command followed by its arguments, run without a shell and without the administrator's token in their environment. Their output is never shown. Before it turns anything on, the tool checks that the administrator's token is accepted. It turns impersonation on, makes one request, and turns it off again whatever happens. If the first enable step fails nothing changed. If a later step fails the stored value is put back. If the tool cannot put the switch back it exits with `IMPERSONATION IS STILL ON` and the declared disable steps to run by hand, and keeps no token.

`mint --user alice --output alice.token` creates a token for a rostered account and writes it, only after the switch is back off, to the new owner-only file named by `--output`. The file must not exist and its directory must; an existing file is never replaced. The token never appears on standard output, standard error or in a URL, and a response of an unexpected shape is described without quoting it. Minting always creates a new token: running it again adds another one, and nothing is replaced or expired. Verify the result with `verify`.

`revoke --user alice` deletes every token the account holds, by identifier, and does not need the account to be on the roster. OpenCloud lists and deletes tokens only for the account that authenticates and ignores the account a request names, so the sweep turns impersonation on for one request to mint a 15 minute token for the account, signs in as the account with it, deletes the others, checks that only its own token is left, deletes that last and requires its own WebDAV request to be refused with 401. A failed delete reports `INCOMPLETE` and the number that remain. The administrator's own tokens are never touched.

`verify --user alice --token-env ALICE_TOKEN` sends a depth-zero PROPFIND with the token and requires 207. With `--revoked` it requires 401, which is how a revoked token is shown not to authenticate; a lost connection never counts as a refusal. The `--timeout` option bounds each request in seconds.

### Minimum privilege

`mint` and `revoke` need an administrator: creating a token for another account works only while `AUTH_APP_ENABLE_IMPERSONATION` is on and only for a session whose role carries the account-management permission (opencloud-eu/opencloud, services/auth-app). `admin.username` names that administrator explicitly, and impersonation is on only for the duration of a mint. `verify` needs no administrator: it uses the named account's own token.

## OpenCloud restore verification

`inventory opencloud restore verify --site restored.yml` logs in to a restored instance and reports what it can actually serve. A restored instance can answer its status endpoint while it authenticates nobody, because the configuration and the identity store came from different installs, and it can authenticate while no storage stands behind the login.

```yaml
version: 1
server: http://127.0.0.1:9200/
account: restore-check
appTokenFile: /srv/restore/restore-check.token
minimumDrives: 1
files:
  - path: Documents/sentinel.txt
    sha256: 2cf24dba5fb0a30e26e83b2ac5b9e29e1b161e5c1fa7425e73043362938b9824
```

The check runs on the host that restored the bytes. It signs in as the ordinary `account` with the app token that `appTokenFile` names, never with the restored administrator password; that file must be a regular file, not a link, readable by its owner only, at most 4096 bytes and not empty. It then requires `/graph/v1.0/me` to answer 200 and name `account`, `/graph/v1.0/drives` to answer 200 with at least `minimumDrives` drives, and every declared file to be served by WebDAV with exactly the declared SHA-256. An instance restored with the same configuration but without its files still logs in and lists drives, so the declared files are what tell a restore from an empty instance. Every failing file is reported. The command only sends GET requests and never prints the credential; success prints `ok: admin authenticated, N drive(s) served, M declared file(s) verified`.

## Client profiles and generated pages

`inventory profile dav|bookmarks --site generate.yml --person ada [--check]` renders one declared person's client configuration, and `inventory catalog portal|clients|interface --site generate.yml [--check]` renders the pages that a site generates from its catalogs. Nothing is read from a network and no credential is read at all: the declaration holds no credential field, and an unknown field such as `password` or `token` is refused by name, never dropped.

```yaml
version: 1
domain: {file: inventory/apps.yml, key: public_domain}  # the one file that already decides the domain
people:                                                  # the Authentik people section
  members:
    - {username: ada, displayName: Ada Alpha, email: ada@example.test, groups: [family]}
dav:                      # profile dav
  group: family
  namespace: test.example.dav
  hostLabel: cal
  organization: Example
  description: CalDAV and CardDAV accounts for the example server.
  outputDirectory: tmp    # the repository-relative directory the profile is written to
bookmarks:                # profile bookmarks
  group: family
  hostLabel: cloud
  label: Example bookmarks
  webdavPath: remote.php/webdav/   # the path of a person's own space on the server
  bookmarkFile: Bookmarks/bookmarks.xbel
  outputDirectory: tmp
portal:                   # catalog portal
  catalog: inventory/portal-catalog.yml
  header: |
    GENERATED from portal-catalog.yml. Edit the catalog, then render again.
  output: compose/homepage/services.yaml
clients:                  # catalog clients
  catalog: inventory/client-catalog.yml
  header: |
    <!-- GENERATED from client-catalog.yml -->

    # Client matrix
  output: docs/client-matrix.md
  hosts: {nas: Appliance}
  appsFile: inventory/apps.yml
  standbyFile: inventory/standby.yml
  acceptedMarker: 'Accepted.'                    # a gap's reason opens with this when the gap is accepted
  trackerMarker: 'Tracked as tracker #'          # or with this and an issue number when it is tracked
  portalCatalog: inventory/portal-catalog.yml   # optional cross-check
  familyGroup: Family                           # optional
interface:                # catalog interface
  endpoints: inventory/lab-interface.yml
  portalCatalog: inventory/portal-catalog.yml
  dhcpFile: inventory/dhcp.yml
  generatedBy: inventory catalog interface
  source: inventory/lab-interface.yml
  output: docs/lab-interface.json
```

Every path is relative to the declaration's directory, at most 1 MiB, read without following a symbolic link. Only the sections that a command uses need to be present, but every present section is validated before any file is read, and every catalog is validated before any file is written.

`profile dav` writes `<outputDirectory>/<person>.mobileconfig`: an Apple configuration profile with a CalDAV and a CardDAV account, no password and no principal URL, so the device asks for the password when the profile is installed. The payload identifiers are version 5 UUIDs of the reverse-DNS identifiers in the namespace, so reinstalling a regenerated profile replaces the accounts. `profile bookmarks` writes `<person>.floccus.export.json` with an explicitly empty `password` and `passphrase`, because a missing password key resolves to the importer's placeholder. The person must belong to the declared group. Profiles name an account and a host, so they are written readable by their owner only; keep the directory out of version control.

`catalog portal` renders the dashboard services page: sections in catalog order, a tile per tiled service with a link built from its host label and the domain, and every value written as a YAML scalar by the YAML 1.1 scalar rules, which quote any text that would read back as another type (`yes`, `on`, `~`, `12`, a date). `catalog clients` renders the per-platform coverage table, the declared gaps, the planned services and every install route; where a service runs is read back out of `truenas_apps` and `standby_stacks`, and `+ standby` marks a service that also has a running stack on the standby machine. The catalog is refused when a platform that the audience holds has neither an app nor a gap, when a platform has both, when a gap does not open with the declared `acceptedMarker` or with `trackerMarker` and an issue number, when an install route is not one that the platform has (`play` is not one), when an app is deployed by neither file, and, with `portalCatalog`, when a live service is not published, a planned one is, or `reach` disagrees with the portal. `catalog interface` renders the domain, the resolvers of the DHCP scope and each declared endpoint with its URL and gate read from the portal catalog; a credential is a name (`sops_key` with `key` or `key_pattern`, `minted_token` with `mint`, or `ssh_key`), and anything that is not shaped like a name is refused.

Without `--check` the command writes the file atomically and prints `wrote <path>` or `unchanged <path>`; it does not touch a file whose bytes already match. With `--check` it writes nothing, prints `OK <path> matches the declarations` and exits 0, or says that the file is stale or missing and exits 1. Output is UTF-8 with line feeds only and a final line feed on every platform, so a render is byte-identical wherever it runs. An invalid declaration or input and an unreadable file exit 2.

## Service placement

`inventory placement check --site placement.yml [--mode constrained|unconstrained] [--json]` decides where each service runs by gates applied in a fixed order, and fails every service that is declared somewhere its own facts do not put it. `inventory placement advise --site placement.yml --service name [--mode ...] [--json]` answers for one service. Both only read the declaration: no network and no credential.

```yaml
version: 1
mode: unconstrained
hosts:
  storage: nas-a
  general: host-b
  appliance: bridge-c
facts:
  gateway:
    pin: storage_address
    why: Serves on the storage host's own address.
  radio-bridge:
    pin: usb_radio
    addon: community
    automation_adjacent: true
  planned-service:
    household_facing: true
    proposal: true
declared:
  - {service: gateway, host: nas-a, source: apps}
  - {service: radio-bridge, host: bridge-c, source: catalog}
  - {service: old-app, host: nas-a, source: apps, movable: true}
```

`hosts` names the three roles that the gates answer with: the `storage` host holds the pool and boots unattended, the `general` host is the default, and the `appliance` runs add-ons and nothing else. Every service has a row of `facts`, all optional: `pin` (`storage_address`, `storage_local`, `pool_data`, `usb_radio`, `igpu_transcode`), `essential`, `replication_primary`, `addon` (`official`, `community`, `appliance`), `automation_adjacent`, `role` (`primary`, `secondary`), `cpu_heavy`, `household_facing`, `proposal`, `pending_move` (the destination host) and `why`, which no gate reads. `declared` says where each service runs today; `movable` marks a service that nothing pins and that is still here, `planned` one that runs nowhere yet. Two entries for one service that name different hosts are a conflict.

The gates are applied top to bottom and the first that answers wins: a storage pin (`pin:...`), the radio pin (the appliance, but only when an add-on exists), the replication direction, recoverability (`essential`), the transcode pin (`ram:transcode`), sustained CPU work (`cpu`), an add-on that is automation-adjacent or secondary (`appliance`), a household-facing service (`ram:household`), and otherwise the general host (`default`). Only the transcode and household gates read the mode: with `constrained` they answer the general host, with `unconstrained` the storage host. The mode is data in the declaration; `--mode` overrides it for one run, even when the declared one is missing or misspelt. A fact that no gate reads, a value outside the vocabulary, a non-boolean flag, and facts that name different hosts at once (`cpu_heavy` beside `essential`, a pin or an appliance add-on; `household_facing` beside the radio pin or an appliance add-on; an add-on beside a storage pin) are refused for that row, because gate order alone would otherwise decide which fact goes unread. A row that is both `cpu_heavy` and `household_facing` is refused: split it in two.

`check` reports one line per service in ordinal order: `ok`, `MOVE` (advice for a movable service, or a decided move that waits for its cutover), `HOLD` (only in `constrained`: a pending move or planned service whose unconstrained answer is still its decision waits for memory) or `FAIL` with the reason beneath. A `pending_move` is a failure once the declaration reaches the destination, on a planned service, and whenever its facts would not send the service there. Rows of facts that nothing declares are validated too, because a proposal must not carry contradictory facts; a row that is neither declared nor a `proposal` is stale. A facts name that YAML reads as a boolean, null or number (an unquoted `on`, `no`, `404`) fails its row: quote it. With `--json` the report is an indented array whose members have their keys in ordinal order. The exit code is 1 when any row fails, and 2 when the mode cannot be resolved or the declaration is invalid.

## Firmware status

`inventory firmware status --site roster.yml [--today 2026-08-31] [--fail-on-behind]` reports what firmware every device in a roster runs, and which ones nobody is watching. It asks no device: the versions are written into the roster by whoever read them, with the date and who read them.

```yaml
version: 1
staleAfterDays: 90            # how old a reading may be before it is stale
devices:
  - device: nas-a
    what: mainboard UEFI
    updatePath: human          # automatic | lane | human
    reader: "dmidecode -s bios-version"
    running: {version: "5.27", readOn: "2026-08-31", readBy: lane}
    latestKnown: {version: "5.27", checkedOn: "2026-08-31"}
  - device: router-d
    what: router firmware
    updatePath: human
    reader: none
    noReaderBecause: The router refuses every authenticated call.
    neverReadBecause: No reader exists.
```

A device has exactly five states, and the order is the design. `BEHIND` (a newer version is known) is the only call to action and prints first. `unknown` (nothing can say what it runs) comes next, because a device with no reader would otherwise disappear from the report and its absence look like health. `unchecked` is a version that was read with nothing to compare it against; knowing what runs is not knowing whether it is old. `stale` is a reading more than `staleAfterDays` before today. `ok` is a fresh reading that matches the newest known version. A device that is behind and also old is `BEHIND`. Rows are ordered by state, then device, then part, each ordinally; the reason of an `unknown` or `unchecked` device is printed beneath it, and a last line counts the states.

The roster is validated completely before it is reported: `staleAfterDays` is required; every device needs `device`, `what`, `updatePath` and `reader`; `reader: none` needs `noReaderBecause`; a device without `running` needs `neverReadBecause`; a running version needs a date and `readBy` of `lane` or `human`. `--today` defaults to the system clock's date. The exit code is 0 when the report is written, even when devices are behind, unknown or stale, because the report is a sweep and not a gate; add `--fail-on-behind` to exit 1 when a device is known to be behind. An invalid roster or date exits 2.

## Radicale restore verification

`inventory radicale verify-restore --root /srv/restore/collection-root --canary-uid restore-canary --expect shared/family` asserts that a restored Radicale collections tree is a usable calendar. Radicale's multifilesystem storage is the directory tree, and a collection is a directory that holds a `.Radicale.props` file. The command reads files only, never follows a symbolic link (a link found anywhere is a failure, and a root that is itself a link is refused), reads at most 64 KiB from a properties file and 8 MiB from an item, and prints no path.

It refuses to call a restore: an absent directory, or one in which no directory holds a `.Radicale.props`, because `restic restore --include` exits 0 having written nothing when the path or tag matches no snapshot; a missing `--expect` collection; a properties file that is unreadable, not a JSON object or holds a non-string value, which the server rejects on read; an item (`.ics` or `.vcf`) that is not a whole iCalendar or vCard object, is empty, stops mid-object or has no `UID`; and a tree that lacks the canary. The canary is a fixed-UID event that the configuration lane plants in the shared collection, because before any client has synced an empty household calendar restores perfectly and the drill would pass on a repository that carries no item data. Obtain the canary UID independently of the restored tree. `--link-name family` (repeatable) accepts a symbolic link of that file name when its target is relative and stays inside the root, because the configuration lane links the shared collection into every home and a restore keeps a link as a link; the link is never followed, and every other link is still a failure. Long UIDs folded over several lines are unfolded before they are compared. Files whose names start with a dot, and files that are not `.ics` or `.vcf`, are not items.

Success prints one line to standard output, for example `OK 1 collection(s), 2 item(s), canary restore-canary present: shared/family`. Every finding is a `FAIL` line on standard error and the exit code is 1.

## Jellyfin startup wizard, administrator and settings

`inventory jellyfin plan|apply|verify --site jellyfin.yml` completes the Jellyfin startup wizard, makes sure the declared administrator is the one that owns the server, and converges the declared network and encoding settings, ordinary accounts and libraries. Jellyfin keeps no configuration file, so everything is reached through its API. One private, versioned declaration names each password by environment variable and never holds it. The tool reads the whole declaration before it reads a password or sends a request, and no output or error contains a password or an access token.

```yaml
version: 1
endpoint: https://media.example.test      # https, or http on a loopback address only
deviceId: inventory-tool                  # optional; how the tool's sessions are listed on the server
administrator:
  name: keeper
  passwordRef: JELLYFIN_ADMIN_PASSWORD
  previousPasswordRef: JELLYFIN_ADMIN_PASSWORD_PREVIOUS   # optional; only while a rotation is in flight
wizard:                                   # the answers the one-way wizard needs
  serverName: media
  uiCulture: en-US
  metadataCountryCode: DE
  preferredMetadataLanguage: en
  enableRemoteAccess: true
  enableAutomaticPortMapping: false
network:                                  # optional; only the members named here are read, compared or written
  knownProxies: [192.0.2.10]
  localNetworkSubnets: [192.0.2.0/24, 100.64.0.0/10]
  enableRemoteAccess: true
  enableUpnp: false
  autoDiscovery: false
encoding:                                 # optional; same rule
  enableThrottling: true
  enableSegmentDeletion: true
  hardwareAccelerationType: qsv
  qsvDevice: /dev/dri/renderD128
  enableHardwareEncoding: true
  hardwareDecodingCodecs: [h264, hevc]
users:                                    # optional; leave out to leave accounts alone
  lockout: 5                              # failed sign-ins before the server disables an ordinary account
  disableUnlisted: true                   # disable (never delete) an enabled account that is not listed and is not the administrator
  accounts:
    - name: alice
      passwordRef: JELLYFIN_ALICE_PASSWORD
libraries:                                # optional
  - name: Films
    collectionType: movies
    path: /media/Films
```

- `plan` prints one `PENDING` line per difference and exits 0; `verify` prints `DRIFT` lines and exits 1; `apply` prints `CONVERGED` lines, then signs in afresh with the declared password, reads everything again and requires a match (`Jellyfin verified.`). A nonempty difference after `apply` is a failure.
- Plan and verify send only GET requests plus the sign-ins that prove a credential. A sign-in creates a session entry on the server under the declared `deviceId`; nothing else is written.
- The wizard is a one-way door. Before it is complete, `plan` and `verify` need no credential and report it as pending. `apply` runs its four POST steps in order; `/Startup/Complete` is a POST with no body (a GET is answered with 405 after the administrator exists). The user step is accepted once: a run interrupted after it resumes only when the declared administrator already signs in, and a wizard that somebody else started is refused and never completed. A server that was set up by another administrator fails at the sign-in, before anything is written.
- A wrong or missing administrator credential fails with no change. While `previousPasswordRef` is set and only the previous generation is live, `plan` and `verify` report the rotation, and `apply` signs in with the previous password, changes the live password, and signs in with the declared one. A password that matches neither generation is a failure, never a reset.
- Configuration documents are replaced as a whole by the API, so a write carries every undeclared member over from what the server holds. Lists are compared without regard to order; an extra or duplicated entry is drift.
- Accounts are matched without regard to case. An ordinary account is never an administrator, is enabled, locks out after `lockout` failed sign-ins and signs in with its declared password (an account whose password no longer works is reset). The administrator is never judged. Unlisted enabled accounts are disabled, never deleted, only when `disableUnlisted` is true.
- Every command signs in as the declared `administrator` and needs an administrator: `Library/VirtualFolders` is guarded by `FirstTimeSetupOrElevated`, user creation and policy changes by `RequiresElevation`, and the system configuration writes by `RequiresElevation` (Jellyfin.Api controllers; an administrator is the only account the API offers for these). The account is named by `administrator.name`; no default is assumed. Created ordinary accounts are never administrators.
- A missing library is created; a library of another type or folder is reported and left for a person, because changing a type deletes the library and its metadata, so `apply` then fails its readback. Undeclared libraries are not judged.

## Vaultwarden smoke

`inventory vaultwarden smoke --site vaultwarden-smoke.yml [--timeout 10]` proves from outside that a Vaultwarden is alive and still shaped as the site intends. The declaration holds no credential, is validated completely before any request is made, and names exact known keys:

```yaml
version: 1
server: https://vault.example.test   # origin only: https, no path, query or credentials
webauthnRpId: vault.example.test     # optional: the host that the registered security keys bind
sso:
  provider: https://auth.example.test
  slug: vaultwarden                  # the provider application whose discovery document is read
```

Each check prints `OK`, `FAIL` when the service answered about the thing checked, or `UNPROVEN` when the check could not run. Nothing unproven is reported healthy, and every check runs even after another failed.

- Alive: `GET /alive` must answer 200 itself. A redirect or an ingress error page is not a live vault.
- Clickjacking guard: `GET /` must answer 200 with `X-Frame-Options: DENY`. The headers of an error page prove nothing, so a non-200 is `UNPROVEN`.
- Two-step iframe: `GET /webauthn-connector.html` must answer 200 with no `X-Frame-Options` or `SAMEORIGIN`. The two-step login prompt is a same-origin iframe, so a guard that reaches it breaks security-key and two-step login.
- Security-key host: with `webauthnRpId`, `GET /api/config` must serve a vault whose host equals it. A moved published name silently detaches every registered security key.
- Single sign-on: `GET /identity/sso/prevalidate` must return a token (it is never printed). A 5xx or no answer is `UNPROVEN`, not "SSO is off".
- Registration: self-registration must be refused. See the one POST below.
- Issuer: the provider's discovery document must be served and name the declared issuer (the same check as `authentik smoke`).

The one POST is `/identity/accounts/register/send-verification-email` with a fixed body for the unroutable address `smoke-probe@example.invalid`. It creates no account. Vaultwarden 1.37 answers 400 or 403 "Registration not allowed" when signups are off, and 2xx when they are on; any other answer is `UNPROVEN`. When signups are on and the server sends mail, that one request asks it to mail the unroutable address. Every other request is a GET.

Vaultwarden 1.37 answers 404 on `/identity/accounts/register` whatever the setting says, so that path cannot tell open signups from closed; the probe above can.

## Recovery verification

`inventory recovery verify --site recovery.yml --service authentik|vaultwarden [--timeout 20]` reads an existing test identity and its data through a recovered service. It provisions nothing: it enrolls no device, grants no consent, creates no user and no item, and decrypts nothing. OpenCloud is read by `inventory opencloud restore verify` and `inventory webdav verify`; the sign-in, token and forward-auth smoke of Forgejo and Authentik by their `smoke` commands.

```yaml
version: 1
authentik:                       # optional section
  server: https://auth.example.test
  address: 192.0.2.10            # optional: connect here instead of resolving the name
  username: recovery-test
  passwordRef: RECOVERY_PASSWORD           # environment variable names, never values
  totpSecretRef: RECOVERY_TOTP_SECRET      # the base32 secret of the identity's enrolled authenticator
  application:
    slug: app-one
    clientId: client-one
    clientSecretRef: RECOVERY_CLIENT_SECRET
    redirectUri: https://app.example.test/callback
  forwardAuth: https://protected.example.test   # optional: a protected origin whose forward-auth answer is read
vaultwarden:                     # optional section
  server: https://vault.example.test
  address: 192.0.2.11
  email: recovery-test@example.test
  userId: 11111111-1111-4111-8111-111111111111
  apiKeyRef: RECOVERY_API_KEY    # the account's personal API key secret
  cipherId: 22222222-2222-4222-8222-222222222222
  attachment:
    id: 33333333-3333-4333-8333-333333333333
    sha256: <64 lower-case hex digits of the encrypted attachment bytes>
```

At least one section is required. The whole file is validated before a credential is read or a request is made. A variable that is unset or a placeholder is `UNPROVEN` by name and nothing is sent. No request leaves the declared origin: a redirect that points elsewhere is read but never requested.

- Authentik sign-in: through the real flow executor, identification, password and the authenticator code; a stage that this check never answers (enrollment, consent) is a `FAIL`. The code is computed only after the next 30-second step has begun, because a code that an earlier run spent is refused as a replay, so a run can wait up to 30 seconds. The session must name the declared user. The session is ended through the default invalidation flow, and a session that survives is reported.
- Authentik exchange: discovery of the application (issuer and token endpoint on the declared origin), an authorization request that must end in a code on the exact registered callback with the original state, the token request with the client secret, the ID-token claims (nonce, expiry, audience, authorized party, issuer) and user info (same user and subject). The signature of the ID token is not verified, which OIDC Core 3.1.3.7 allows for a direct TLS token request.
- Forward auth: with `forwardAuth`, the embedded outpost must answer 2xx for the protected origin and name the user in `X-Authentik-Username`.
- Vaultwarden: the API key signs in (exactly one attempt, so a wrong key cannot lock the account), the profile is the declared email, the item exists, is the account's own and is not in the trash, its name and notes (and key, if any) are well-formed encrypted strings of type 2 (16-byte IV, whole blocks, 32-byte MAC), and the attachment is served with the recorded SHA-256 of its encrypted bytes (an attachment over 1 MiB is `UNPROVEN`). The master password is never used: the key derivation of a Vaultwarden account is Argon2id, which the platform cryptography does not provide, so nothing is decrypted.

The POST requests are exactly these: the flow executor answers (`/api/v3/flows/executor/<flow>/`, identification, password, code), `/application/o/token/` (a form with the code and client secret), and `/identity/connect/token` of Vaultwarden (the API-key sign-in). Everything else is a GET. No output contains a password, secret, token, cookie, cipher text, identifier from the vault item or decrypted content.

## Shared secrets in a Vaultwarden organization collection

`inventory vaultwarden sync plan|apply|verify --site vault.yml [--root dir] [--age-identity file] [--inventory file]` converges the items of one organization collection from the site's encrypted store, signing in as a non-human sync account. The tool speaks the server's HTTP API directly: it starts no child process for the vault, and a private key never leaves the process. Key derivation, the encrypted-string format and the RSA key wrapping are hand-written on `System.Security.Cryptography` in the internal `SharedKernel.Cryptography` library, with Argon2id (RFC 9106) and BLAKE2b (RFC 7693) implemented there too; no third-party package is used.

Privilege: the sync account needs the smallest organization role that may edit any collection, which in Vaultwarden is a manager with access to all collections. Items are read through `GET api/ciphers/organization-details`, which Vaultwarden guards with `ManagerHeadersLoose` (a manager, a custom member or above) and then with `can_list_all_ciphers()`, and `can_edit_any_collection()` (`has_full_access() || has_custom_permission(EditAnyCollection)`) satisfies that; items are written through `ciphers/create`, `ciphers/{id}/admin` and `delete-admin`, and a collection is created through `POST api/organizations/{id}/collections`, which a manager may do only with access to all collections. The server shows such a manager as role 4 (custom) whose `permissions.editAnyCollection` is true. The command refuses before any change an administrator, an ordinary user, a manager or custom member without that right, and an owner unless the declaration sets `organization.create: true`, which is the only case that needs ownership (creating the organization makes the account its owner). The rule was read from the upstream source (`src/api/core/organizations.rs`, `src/db/models/organization.rs`, `src/auth.rs`) of the main branch and is proven against the tool's own fake server and two real servers, not against every upstream release. The account email must be ASCII, because Bitwarden lowercases it with full Unicode case mapping before it derives the key. An item `uri` must be an absolute http or https address without a user name or password. No account, device or field names are built in except the default device label `sharedkernel-vault-sync` and the default hidden-field name `token` of a note.

```yaml
version: 1
endpoint: https://vault.example.test       # https, or http for a loopback address only
account:
  email: sync@example.test
  name: Sync
  passwordRef: VAULT_MASTER                # environment variable name, or passwordSecret: "app.sops.yaml#vault.master"
  register: true                           # apply may register the account when it does not exist
  kdf: {type: argon2id, iterations: 3, memoryMiB: 64, parallelism: 4}   # or {type: pbkdf2, iterations: 600000}
  maxMemoryMiB: 1024                       # optional ceiling for Argon2id memory, at most 1024
organization:
  name: Home
  create: true                             # apply may create the organization when the account belongs to none by that name
collection: Shared
items:
  - {name: alpha token, kind: note, secret: "app.sops.yaml#vault.alpha", field: token}
  - {name: beta login, secret: "app.sops.yaml#vault.beta", username: svc, uri: "https://beta.example.test", seedOnly: true}
```

Behaviour:

- A declaration names references only. A master password is an environment variable name or an encrypted-store reference; every item value is an encrypted-store reference read through the same audited SOPS path as the other protected commands, one value at a time, after the recipient policy check when `--inventory` is given. Nothing secret appears in output, plan lines, exceptions, temporary files or the process argument list.
- `plan` and `verify` send only reads and the sign-in that proves the credential. `apply` runs the cryptographic self-test first, before any registration, and then converges. Every `apply` ends with a fresh read and requires every declared item to match.
- The declared key derivation must equal what the server announces. Nothing is ever derived under announced settings: a server that announces anything other than the declared settings, including values outside the supported ranges or above the declared memory ceiling, receives no sign-in. A server also announces invented settings for an address it does not know, so with `register: true` that case is treated as a missing account and `apply` registers it under the declared settings. An answer that is not in the documented shape is refused.
- A refused sign-in is tried once. With `register: true`, `apply` then asks the server to register the account; a server that declines (the address is taken with another master password, registration is closed, or verification needs mail) is reported and not retried.
- Items are matched by decrypted name within the collection. Two live items with the declared name are refused. An update starts from the live item and changes only the attributes the site declares, so a second factor, a custom field or an extra address that a person added survives. `seedOnly: true` writes the value only when the item does not exist.
- Deletion policy: nothing is ever deleted. Items in the collection that the declaration does not mention are reported as `NOTE` and left alone. When a declared item exists with another type, the old item moves to the trash, where a person can restore it, and the new one is created.

Not covered: inviting and confirming members, per-person and custodial collections, and the metrics gauge and heartbeat.

## Accounts and privileges of the Home Assistant, Immich, Paperless, OpenCloud and Jellyfin commands

Every command signs in as an account the declaration names. Where the service reports the account, an over-privileged or different account is refused before any change, with exit 2, a message that names the account and no secret.

### Home Assistant

The declaration names up to three accounts: `owner` (required), `administrator` and `reader` (each `username`, `name`, `passwordRef`). `auth/current_user` reports a display name, not a login, so `name` is what the check compares. Home Assistant requires an administrator for `config/auth/*`, `config/core/update`, `check_config`, `backup/*`, backup upload and the config-flow POST, and the owner for `admin_change_password` (`components/config/auth_provider_homeassistant.py`). Creating a local credential (`config/auth/create`, `config/auth_provider/homeassistant/create`) needs an administrator, not the owner. Listing config entries has no permission check.

| Command | Account | Refused when |
| --- | --- | --- |
| `accounts apply` | administrator; owner with `--reset-password` | without the flag the account is the owner or is not an administrator; with it the account is not the owner |
| `accounts plan`, `accounts verify`, `config check`, `config plan`, `config apply`, `config verify`, `restore verify`, `restore confirm`, `camera apply` | administrator | the account is the owner, or is not an administrator |
| `camera plan`, `camera verify` | reader | the account is the owner or an administrator |
| onboarding `plan`, `apply`, `verify` | owner | the account is not the owner (first-run onboarding creates the owner) |

The `http/config`, `http/config/configure` and `http/config/promote` commands accept a non-owner administrator and refuse the reader. `supervisor/api` cannot be reached in a container appliance, so its privilege is taken to be administrator. The administrator and reader must be distinct from every declared person, because `accounts apply` must never manage the account it signs in as; the owner creates both once in Home Assistant. People are created in the `system-admin` group, which is unchanged and unreviewed.

### Immich

`photos import` and `photos verify-window` sign in with the API key in `photos.apiKeyRef`, owned by the non-administrator account `photos.email` (both are declared together). The key needs `asset.upload`, `asset.statistics` and `user.read`; `user.read` exists only so that `GET users/me` can prove the owner is not an administrator (`x-immich-permission: user.read` in the OpenAPI document). A key whose owner reports `isAdmin`, belongs to another email, or cannot read `users/me` is refused with exit 2 before any upload. The `admin` commands remain administrator-only by design (`admin/users` and `system-config` require `admin: true`).

Whether the first administrator exists is read from `server/config`, because its documented replacement `GET /public/config` does not report `isInitialized`.

### Paperless

`documents verify` reads the token of the ordinary account named by `library.readback.user`. After the anonymous challenge it calls `GET /api/ui_settings/` with the token (the account needs the `view_uisettings` permission as well as `view_document`; without it Paperless answers 403 and the command exits 2) and refuses (exit 2) a token whose `user.username` differs, whose `is_superuser` or `is_staff` is true, or whose `permissions` lack `view_document`, before it requests the document (`UiSettingsView` in paperless-ngx). A declaration without `readback.user` fails before any request.

### OpenCloud

`restore verify` uses the private `appTokenFile` of an ordinary account only. `token mint` and `token revoke` genuinely need an administrator: the auth-app endpoint creates tokens for other users only for an administrator while impersonation is on. `restore verify` asks `GET /graph/v1.0/me?$expand=appRoleAssignments`, which a live server answers with `appRoleAssignments: [{appRoleId, principalId, resourceId, ...}]`; a token whose account holds the administrator role (`71881883-1768-46bd-a24d-a356a2afdf7f`) is refused with exit 2 before anything else is read, and an answer without the role assignments fails, never passes. Other roles, such as Space Admin, are not judged.

### Jellyfin

Every Jellyfin command needs the administrator (`Library/VirtualFolders` and the configuration writes require elevation). The sign-in is checked first: the account that signs in must carry the declared name and `Policy.IsAdministrator`; otherwise the command stops with exit 2 before any request beyond the sign-in.
