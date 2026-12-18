# Forgejo hosting for Aspire

Compose a rootless Forgejo server and choose the PostgreSQL database it uses. This package pins the Forgejo 17.0.1 rootless image to its digest and probes `/api/healthz`. The built-in installer is locked, public registration is disabled, and only the web endpoint is exposed by default.

```csharp
var server = builder.AddPostgres("postgres")
    .WithImageTag("18.6-trixie")
    .WithImageSHA256("e3d24f6906d0760bf4da0dae872415391ededefad23fd471c47dc53b0ddf3c42")
    .WithVolume("example-pg", "/var/lib/postgresql");
var database = server.AddDatabase("repo-db", "repositories");
var forgejo = builder.AddForgejo("git", database)
    .WithDataVolumes("example-repositories", "example-config")
    .WithSshEndpoint("git.example", 4022);
```

The caller controls database credentials, storage, addresses and exposure. `AddForgejo` uses references to the database resource's username, password and endpoint. Set the canonical external URL with `WithEnvironment("FORGEJO__server__ROOT_URL", ...)` when the service is behind a proxy. Otherwise a local run advertises the address of its own endpoint, so the clone URLs it shows work on this machine. The health endpoint establishes readiness to receive requests. An operator provisions the initial account separately.

## HTTPS

A local run serves HTTPS on the endpoint named `http` when the machine has a trusted development certificate (`aspire certs trust`), and HTTP when it has none, as on most build servers. Choose another certificate with `WithHttpsCertificate`, or HTTP with `WithoutHttpsCertificate`. The server cannot open a key that is protected by a password, so such a certificate stops the resource.

A publish serves HTTP, because the proxy in front of it terminates TLS.

Git has its own list of trusted authorities. If it refuses the development certificate, point `http.<url>.sslCAInfo` at the exported public certificate. Keep `http.sslVerify` on.

## Storage

Persist `/var/lib/gitea` for repositories and local application data and `/etc/gitea` for instance configuration. Treat the configuration as secret. Recover both together with the corresponding PostgreSQL database. The integration suite stops the writer, takes a logical PostgreSQL dump and a filesystem archive, restores into fresh storage, and retrieves the original private Git blob through a second instance's API.
