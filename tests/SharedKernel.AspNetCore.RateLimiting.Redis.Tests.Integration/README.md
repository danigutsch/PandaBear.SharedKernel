# SharedKernel.AspNetCore.RateLimiting.Redis.Tests.Integration

Integration tests of `SharedKernel.AspNetCore.RateLimiting.Redis` against a real Redis server.

## Scope

The store tests run the store's script on a Redis server: concurrent increments from two connections, as two replicas hold them, are
counted exactly once; the first permit of a window sets the window as the key's expiry, a key left without one gets it, and a new
window counts from zero once Redis removed the key; a key that holds no count is an outage. The replica test runs the shared remote-IP
policy in two in-process hosts that count in that server through the ASP.NET Core rate-limiting middleware, and checks that the keys
hold a digest of the client address and never the address.

The server comes from `RedisServerFixture`, the assembly fixture of [SharedKernel.Redis.Testing](../SharedKernel.Redis.Testing/README.md):
when `SHAREDKERNEL_TESTING_REDIS_CONNECTION_STRING` is set it borrows the server that another process owns, otherwise it starts a Redis
container once for the assembly through the Aspire application model. Each test writes under a key prefix of its own. Starting a
server needs a working container runtime (Docker or Podman).

The registration tests need no server: a host without the connection string has no store, a configured store fails fast and adds no
health check, and a Redis that refuses connections or accepts them and never answers is reported as unavailable within the command
timeout.

## See Also

- [tests/README.md](../README.md)
