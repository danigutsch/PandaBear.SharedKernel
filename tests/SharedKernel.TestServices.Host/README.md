# SharedKernel.TestServices.Host

The one process that runs every service the test assemblies of this repository share, once per CI run; not a package.

`dotnet ci run --slice services` starts it as the slice's `service` (see `.config/sharedkernel-ci.json`). It composes each
service with the helper that the borrowing fixtures use, so the host and the fixtures cannot drift apart:

- the PostgreSQL server `postgres`, from `SharedKernel.Npgsql.Testing`;
- the Redis server `redis`, from `SharedKernel.Redis.Testing`;
- Umami, from `SharedKernel.Aspire.Hosting.Umami.Testing`, with its data in the database `umami` on that same server
  (`AddUmami(name, database)`) and the website `site`, which the website resource sets up in Umami when Umami is ready.

The host accepts the requested variable names as separate arguments. With no arguments it starts every configured fixture. Requesting Umami also starts its PostgreSQL database. A PostgreSQL-only or Redis-only selection starts one container. It writes the file that
`SHAREDKERNEL_TESTING_SERVICES_READY_FILE` names all at once and readable by the current user only, one UTF-8 `NAME=value` line each:

| Variable | Value |
| --- | --- |
| `SHAREDKERNEL_TESTING_POSTGRESQL_CONNECTION_STRING` | The server connection string, with its password. |
| `SHAREDKERNEL_TESTING_REDIS_CONNECTION_STRING` | The Redis connection string, with its password. |
| `SHAREDKERNEL_TESTING_UMAMI_CONNECTION_STRING` | `Endpoint={Umami's address};WebsiteId={id}`, or `Unavailable` when Umami did not start. |
| `SHAREDKERNEL_TESTING_FORGEJO_RECOVERY_CONNECTION` | Private credentials for the recovered Forgejo resource fixture. |
| `SHAREDKERNEL_TESTING_SITE_RECOVERY_CONNECTION` | The site recovery fixture's two Compose projects, private test directory, read-only repository credential and expected Git object ID. |
| `SHAREDKERNEL_TESTING_SYNCTHING_CONNECTION` | Synthetic site declarations and the four container identities used to verify both peers before and after recreation. |

A PostgreSQL or Redis server that does not start exits 1 without a ready file. Umami that does not start within five minutes, or a website
that cannot be set up, does not hold the PostgreSQL tests back: the host writes the reason to standard error and hands over
`Unavailable`, which fails every Umami test with a message that points at that report. The host prints no value it hands over.

Once the services run, the host writes one line to standard output that names the containers it started, dependencies included, and
the variables it hands over, for example `The test services started the containers postgres, umami and hand over
SHAREDKERNEL_TESTING_UMAMI_CONNECTION_STRING.` In CI the line is in `service-services.stdout.log`, so the evidence of a run shows what
its selection provisioned.

It stops the services and exits 0 when standard input ends or fails, or SIGTERM, SIGINT or SIGHUP arrives; a second signal ends it at
once. `tests/README.md` describes how to run it by hand. Its tests are in `SharedKernel.Npgsql.Tests` (`ReadyFileTests`,
`ShutdownRequestTests`, `SharedTestServicesTests`), and the Umami hand-over in `SharedKernel.Aspire.Hosting.Umami.Tests.Integration`.

The preview workflow invokes the built host with `--dotnet-test` followed by the normal test arguments. It passes the service values to the child process, streams the test output and returns its exit code. The host removes its containers when the suite passes or fails, and when a signal cancels it: it then ends the suite's process tree first and exits 1. `DotnetTestTests` covers the three outcomes with a stand-in suite.

## See Also

- [tests/README.md](../README.md)
- [docs/development.md, Shared test services](../../docs/development.md#shared-test-services)

When the Forgejo recovery suite is selected, the host adds two databases on the same PostgreSQL server, a source Forgejo and a recovery target. It stops the writer, fences only the source database, and restores the snapshot into fresh storage. The test receives a loopback recovery endpoint and an ephemeral login through the private ready file and verifies the Git blob independently. The host owns the volumes until the suite exits.

The site recovery suite publishes two different site YAML files through the AppHost. Each project has its own PostgreSQL cluster, Forgejo storage and loopback endpoint. The host seeds a private repository on the source and creates a stopped target. The test drives capture, fencing, restoration and independent API readback through the production recovery command.
