# Forgejo hosting for Aspire

Compose a rootless Forgejo server and choose the PostgreSQL database it uses. This package pins the Forgejo 17.0.1 rootless image to its digest and probes `/api/healthz`. The built-in installer is locked, public registration is disabled, and only the web endpoint is exposed by default.

```csharp
var server = builder.AddPostgres("postgres")
    .WithImageTag(PostgresContainerImageTags.Tag)
    .WithImageSHA256(PostgresContainerImageTags.Digest)
    .WithVolume("example-pg", "/var/lib/postgresql");
var database = server.AddDatabase("repo-db", "repositories");
var forgejo = builder.AddForgejo("git", database)
    .WithDataVolumes("example-repositories", "example-config")
    .WithSshEndpoint("git.example", 4022);
```

The caller controls the database image, credentials, storage, addresses and exposure. `PostgresContainerImageTags` in `PandaBear.SharedKernel.Aspire.Hosting` names a pinned PostgreSQL image; this package does not reference it, so any pinned tag and digest work. `AddForgejo` uses references to the database resource's username, password and endpoint. Set the canonical external URL with `WithEnvironment("FORGEJO__server__ROOT_URL", ...)` when the service is behind a proxy. Otherwise a local run advertises the address of its own endpoint, so the clone URLs it shows work on this machine. The health endpoint establishes readiness to receive requests. A local run can create the first account and fill the server, see [Seeding](#seeding); on a deployed server an operator does that.

## HTTPS

A local run serves HTTPS on the endpoint named `http` when the machine has a trusted development certificate (`aspire certs trust`), and HTTP when it has none, as on most build servers. Choose another certificate with `WithHttpsCertificate`, or HTTP with `WithoutHttpsCertificate`. The server cannot open a key that is protected by a password, so such a certificate stops the resource.

A publish serves HTTP, because the proxy in front of it terminates TLS.

Git has its own list of trusted authorities. If it refuses the development certificate, point `http.<url>.sslCAInfo` at the exported public certificate. Keep `http.sslVerify` on.

## Seeding

Give a local server an administrator and a repository to work with:

```csharp
var sample = forgejo
    .WithAdministrator("example-owner")
    .AddRepository("sample", "../../samples/library")
    .WithIssue(new ForgejoSeedIssue("Add a guide", "Explain the first steps.") { Labels = ["agent: ready"] })
    .WithIssue(new ForgejoSeedIssue("Change the license", "Please.") { Author = "example-visitor" });

worker.WithReference(sample).WaitFor(sample);
```

The account exists before the server starts. Its password is generated and kept in the user secrets of the AppHost, unless you pass a parameter. A kept account gets the current password at each start.

The repository starts with one commit of the folder's files on `main`. Hidden files are included; links and the folders `.git`, `bin` and `obj` are not, and files lose their executable bit. Labels and issue authors are created when they are missing. The resource is running once all of it is there. If a step fails, the resource log names the request and its status, and restarting the server continues where it stopped.

`WithReference` passes `Endpoint={server};Repository={owner}/{name};Token={access token}`. The token can write to the owner's repositories and issues. Each AppHost run replaces it, so read it from the reference and do not store it.

A repository that has a commit is left alone, so a kept server keeps your changes.

A publish creates no account and no repository, and has no token: add the reference in run mode only.

## Webhooks

Send the events of a seeded repository to another resource, also when it runs outside a container:

```csharp
var secret = builder.AddParameter("webhook-secret", secret: true);
sample.WithWebhook(worker.GetEndpoint("https"), "/webhooks/sample", secret, "issues_only", "issue_label");
```

Forgejo signs each delivery with the secret in `X-Hub-Signature-256`. The event `issues` covers everything about issues, comments included; `issues_only` leaves out comments, labels, assignments and milestones. The server checks the certificate of the receiver, and trusts the development certificate.

The repository is running once its webhooks are set up. Each start replaces the webhook with the same path, because addresses and secrets change between runs. Forgejo refuses private addresses unless they are listed, so this sets `FORGEJO__webhook__ALLOWED_HOST_LIST` to the hosts of the receivers, on any port. Add your own hosts with a later `WithEnvironment`, which has to repeat them. A publish has no webhooks.

Forgejo does not repeat a failed delivery. A receiver that must not miss a change also has to look for changes itself.

## Storage

Persist `/var/lib/gitea` for repositories and local application data and `/etc/gitea` for instance configuration. Treat the configuration as secret. Recover both together with the corresponding PostgreSQL database. The integration suite stops the writer, takes a logical PostgreSQL dump and a filesystem archive, restores into fresh storage, and retrieves the original private Git blob through a second instance's API.
