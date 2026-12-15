# SharedKernel.AspNetCore.Authentication.Bff.Npgsql

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

PostgreSQL implementations of the two coordination contracts of [SharedKernel.AspNetCore.Authentication.Bff](../SharedKernel.AspNetCore.Authentication.Bff/README.md),
for a host that runs more than one instance:

- `PostgreSqlUserSessionLock` implements `IUserSessionLock` with a transaction advisory lock per session, so a rotated refresh token
  is never redeemed twice. The lock holds one connection and one transaction until its handle is disposed; disposing twice releases
  once, and a cancelled wait gives up without taking the lock.
- `PostgreSqlUserTokenCacheConcurrency` implements `IUserTokenCacheConcurrency`. It replaces or removes an entry of the PostgreSQL
  distributed cache table only when the protected bytes still match what the caller read, and a replacement never revives an
  expired entry. The table has the layout of the PostgreSQL distributed cache (`id`, `value`, `expiresattime`,
  `absoluteexpiration`, `slidingexpirationinseconds`); its schema and name are options, and they are quoted as identifiers.
- `PostgreSqlBffDataSources` creates the two data sources. The token cache one is separate because a refresh holds a lock
  connection while it replaces an entry; it has short timeouts and never logs parameters or error details, which can carry protected
  token material.

```csharp
services.AddPostgreSqlBffCoordination(connectionString, options =>
{
    options.LockKeyPurpose = "Company.Web.UserSession:";
    options.Schema = "security";
    options.Table = "cookie_tickets";
});
services.AddUserTokenManagement();
```

Call `AddPostgreSqlBffCoordination` before `AddUserTokenManagement`, so these registrations replace the in-process defaults. The
lock identity is `LockKeyPurpose + sessionId` hashed to a 64-bit key: keep the purpose of a deployed host stable, because instances
with different purposes do not exclude each other, and use a purpose that no other advisory lock of the database uses.

The package takes no key-ring or cookie-ticket persistence: the host owns its schema, migrations and data protection.
