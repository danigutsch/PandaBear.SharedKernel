namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Builds the declaration and the healthy store that the store proof tests start from.</summary>
internal static class StoreProofSetup
{
    /// <summary>The query that proves the application is scraped.</summary>
    internal const string Up = "up{job=\"app\"}";

    /// <summary>The query that proves the exporter's credential works.</summary>
    internal const string Pg = "pg_up{instance=\"db\"}";

    /// <summary>The query that proves the wrong credential was refused.</summary>
    internal const string Refused = "count(refused)";

    /// <summary>The synthetic section.</summary>
    internal const string Section = """
        storeProofs:
          store: https://metrics.test
          bearerRef: STORE_REF
          queries:
            - name: app-scraped
              query: 'up{job="app"}'
              expect: "== 1"
              failure: the application is not scraped
            - name: exporter-login
              query: 'pg_up{instance="db"}'
              expect: "== 1"
              failure: the exporter cannot log in to the database
            - name: wrong-credential-refused
              query: 'count(refused)'
              expect: '> 0'
              failure: the database accepted the wrong credential
        """;

    /// <summary>Appends a section to the Forgejo smoke declaration.</summary>
    internal static string Forgejo(string section = Section) => ForgejoSmokeFixture.Declaration + "\n" + section + "\n";

    /// <summary>Appends a section to the Authentik smoke declaration.</summary>
    internal static string Authentik(string section = Section) => AuthentikSmokeFixture.Declaration + "\n" + section + "\n";

    /// <summary>Creates a Forgejo fixture whose store requires the bearer and answers every proof.</summary>
    internal static ForgejoSmokeFixture Healthy()
    {
        var f = new ForgejoSmokeFixture();
        f.Secrets["STORE_REF"] = FakeStoreProofStore.Bearer;
        f.Store.RequireBearer = true;
        f.Store.Vector(Up, "1");
        f.Store.Vector(Pg, "1");
        f.Store.Vector(Refused, "4");
        return f;
    }
}
