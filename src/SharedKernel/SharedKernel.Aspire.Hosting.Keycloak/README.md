# SharedKernel.Aspire.Hosting.Keycloak

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Aspire hosting integration for a local Keycloak identity provider that imports a realm when it starts.

## Usage

```csharp
var identity = builder.AddKeycloak("identity", realm: "my-realm", realmImportDirectory: realmDirectory)
                      .WithEnvironment("WEB_CLIENT_SECRET", webClientSecret);

builder.AddProject<Projects.Web>("web").WaitFor(identity);
```

The realm files of `realmImportDirectory` are mounted read-only at `/opt/keycloak/data/import` and imported by
`start-dev --import-realm`. The files own the clients and users of the realm; a value that a file substitutes with
`${NAME}` is passed with `WithEnvironment`, and a secret is a parameter, so a realm file never holds one. The
bootstrap administrator is `admin` with the generated secret parameter `{name}-admin-password`.

The resource waits on `/realms/{realm}/.well-known/openid-configuration`. `KeycloakResource.Authority` is the issuer
address of the realm for a reference expression. The image is pinned by tag and digest. `start-dev` is for a local run,
never a deployment, and the data lives and dies with the container.
