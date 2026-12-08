# Forgejo hosting for Aspire

Compose a rootless Forgejo server and choose the PostgreSQL database it uses. This package pins the Forgejo 17.0.1 rootless image to its digest and probes `/api/healthz`. The built-in installer is locked, public registration is disabled, and only HTTP is exposed by default.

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

The caller controls database credentials, storage, addresses and exposure. `AddForgejo` uses references to the database resource's username, password and endpoint. Set the canonical external URL with `WithEnvironment("FORGEJO__server__ROOT_URL", ...)` when the service is behind a proxy. The health endpoint establishes readiness to receive requests. An operator provisions the initial account separately.

Persist `/var/lib/gitea` for repositories and local application data and `/etc/gitea` for instance configuration. Treat the configuration as secret. Recover both together with the corresponding PostgreSQL database. The integration suite stops the writer, takes a logical PostgreSQL dump and a filesystem archive, restores into fresh storage, and retrieves the original private Git blob through a second instance's API.
