namespace SharedKernel.InfrastructureInventory.Yaml.Tests;

/// <summary>Synthetic placement behind the native Compose artifact used by these tests.</summary>
internal static class ServiceArtifactFixture
{
    /// <summary>A reviewed synthetic native artifact.</summary>
    internal const string Compose = """
        services:
          store:
            image: docker.io/library/postgres@sha256:aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa
            restart: unless-stopped
            environment:
              POSTGRES_USER: postgres
              POSTGRES_HOST_AUTH_METHOD: scram-sha-256
              POSTGRES_INITDB_ARGS: --auth-host=scram-sha-256 --auth-local=scram-sha-256
              POSTGRES_DB: repos
              POSTGRES_PASSWORD: ${DB_PASS}
            healthcheck:
              test: [CMD, pg_isready, -U, postgres, -d, repos]
              interval: 10s
              timeout: 5s
              retries: 10
              start_period: 20s
            volumes: [{type: bind, target: /var/lib/postgresql, source: /srv/test/database, read_only: false}]
            networks: [aspire]
          forge:
            image: codeberg.org/forgejo/forgejo@sha256:bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb
            restart: unless-stopped
            environment:
              FORGEJO__security__INSTALL_LOCK: true
              FORGEJO__service__DISABLE_REGISTRATION: true
              FORGEJO__server__DISABLE_SSH: true
              FORGEJO__database__DB_TYPE: postgres
              FORGEJO__database__USER: postgres
              FORGEJO__database__HOST: store:5432
              FORGEJO__database__NAME: repos
              FORGEJO__database__PASSWD: ${DB_PASS}
              FORGEJO__server__ROOT_URL: https://git.example.test/code/
            volumes:
              - {type: bind, target: /etc/gitea, source: /srv/test/forge/config, read_only: false}
              - {type: bind, target: /var/lib/gitea, source: /srv/test/forge/data, read_only: false}
            healthcheck:
              test: [CMD, curl, -fsS, -o, /dev/null, 'http://localhost:3000/api/healthz']
              interval: 10s
              timeout: 5s
              retries: 10
              start_period: 20s
            depends_on: {store: {condition: service_healthy}}
            ports: ['[2001:db8::b]:8181:3000']
            networks: [aspire]
        networks: {aspire: {driver: bridge}}
        """;

    /// <summary>Builds the declared IPv6 Forgejo and PostgreSQL host.</summary>
    internal static InfrastructureInventory.Inventory Site()
    {
        var host = new InventoryHost("host", [], [new InventoryAddress("web", "2001:db8::b")], new Dictionary<string, string>(StringComparer.Ordinal))
        {
            Management = new HostManagement(new ManagementSsh("web", 22, "owner", "host.pub", "SITE_KEY"), "site", "/srv/site/stage", "/srv/site/state")
        };
        var db = new PostgresService("store", "host", "/srv/test/database", "repos", "db-pass", "passwords.sops.yaml#db");
        var forge = new ForgejoService("forge", "host", "/srv/test/forge", "store", "web", 8181) { ExternalUrl = new Uri("https://git.example.test/code/") };
        return new InfrastructureInventory.Inventory([host], [new InventoryNetwork("web")], []) { Services = [db, forge] };
    }
}
