namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Names the states a custody store starts from in the minting tests.</summary>
internal static class InventoryCustodyStores
{
    /// <summary>The application file, with the keys that a mint must keep.</summary>
    public const string ApplicationFile = "service:\n  keep: kept-value\nother: kept-too\n";

    /// <summary>Creates a store whose application file holds other keys that a mint must keep.</summary>
    public static CustodyStore WithApplicationSecrets() =>
        Seeded("secrets/app.sops.yaml", ApplicationFile);

    /// <summary>Creates a store whose PostgreSQL file is declared but holds no certificate or key.</summary>
    public static CustodyStore WithEmptyPostgresSecrets() => Seeded("secrets/pg.sops.yaml", "postgres: {}\n");

    private static CustodyStore Seeded(string path, string content)
    {
        var store = new CustodyStore();
        store.Write(path, content);
        store.Write("credentials.yml", "version: 1\n");
        return store;
    }
}
