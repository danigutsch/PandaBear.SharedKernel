# SharedKernel.Redis.Testing

Test support for the tests of this repository that need a real Redis server; not a package.

`RedisTestServerFixture` gives the tests of an assembly one Redis server, resolved when the first test asks for it and never before, so
a run that selects no such test starts no container:

- Borrow: when `SHAREDKERNEL_TESTING_REDIS_CONNECTION_STRING` is set, its value is the StackExchange.Redis connection string of a server
  that another process owns. The fixture never starts or stops that server. A value that is not a connection string with an endpoint
  fails every test that needs the server with a message that names the variable and never repeats the value, which carries the
  password. A set variable never falls back to a server of the assembly's own, because that would hide a broken owner and start a
  second container.
- Own: when the variable is not set or is blank, the fixture starts a Redis container through its `CreateBuilder` override, once for
  the assembly, and stops it when the assembly is done. A failed start is cached, so it fails every test that needs the server instead
  of repeating the startup timeout.

Tests share the server, so each test uses keys of its own, such as keys under a prefix with a new GUID, and never flushes the server.

The `CreateBuilder` override must stay in the executable test assembly with `NoInlining`, because Aspire finds its DCP metadata by
walking the call stack.

`RedisTestServer` composes the server for both owners: the fixture, and the shared test-services host of this repository. See
`tests/README.md` in the repository.

## See Also

- [SharedKernel.AspNetCore.RateLimiting.Redis](../../src/SharedKernel/SharedKernel.AspNetCore.RateLimiting.Redis/README.md)
- [SharedKernel.AspNetCore.RateLimiting.Redis.Tests.Integration](../SharedKernel.AspNetCore.RateLimiting.Redis.Tests.Integration/README.md)
