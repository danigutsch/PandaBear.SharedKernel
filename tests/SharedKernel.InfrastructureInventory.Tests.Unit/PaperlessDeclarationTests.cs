namespace SharedKernel.InfrastructureInventory.Tests.Unit;

/// <summary>Exercises the separation between local state, mounted originals and operator-only custody.</summary>
public sealed class PaperlessDeclarationTests
{
    [Theory]
    [InlineData("valid", true)]
    [InlineData("no-oidc", true)]
    [InlineData("bind-source", false)]
    [InlineData("relative-library", false)]
    [InlineData("foreign-root", false)]
    [InlineData("stage-overlap", false)]
    [InlineData("state-overlap", false)]
    [InlineData("other-library", false)]
    [InlineData("db-collision", false)]
    [InlineData("broker-collision", false)]
    [InlineData("user-collision", false)]
    [InlineData("user", false)]
    [InlineData("email", false)]
    [InlineData("http", false)]
    [InlineData("url-path", false)]
    [InlineData("marker", false)]
    [InlineData("receipt", false)]
    [InlineData("size", false)]
    [InlineData("id", false)]
    [InlineData("language", false)]
    [InlineData("missing-languages", false)]
    [InlineData("repeat-languages", false)]
    [InlineData("polling", false)]
    [InlineData("stability", false)]
    [InlineData("workers", false)]
    [InlineData("threads", false)]
    [InlineData("shared-passphrase", false)]
    [InlineData("missing-file", false)]
    public void Requires_distinct_storage_receipts_and_native_resource_names(string fault, bool allowed)
    {
        // Arrange
        var receipt = new PaperlessReceipt("account.sops.yaml#token", fault == "id" ? 0 : 7, fault == "size" ? 0 : 44, fault == "receipt" ? "z" : new string('b', 64));
        var root = fault switch { "relative-library" => "mnt/docs", "bind-source" => "/srv/archive/library", "foreign-root" => "/srv/metrics", _ => "/mnt/paperless" };
        var passphrase = fault switch { "missing-file" => "other.sops.yaml#value", "shared-passphrase" => receipt.TokenSecret, _ => "account.sops.yaml#export" };
        var library = new PaperlessLibrary(root, fault == "marker" ? new string('g', 64) : new string('a', 64), passphrase, receipt);
        var owner = new PaperlessOwner(fault == "user" ? "bad login" : "archivist", fault == "email" ? "absent" : "keeper@example.test", new("owner-key", "account.sops.yaml#owner"));
        string[] languages = fault switch { "missing-languages" => [], "repeat-languages" => ["eng", "eng"], "language" => ["EN2"], _ => ["eng", "por"] };
        var consumer = new PaperlessConsumer(fault == "polling" ? 0 : 45, fault == "stability" ? 0 : 15, fault == "workers" ? 0 : 2, fault == "threads" ? 0 : 2);
        var settings = new PaperlessSettings(owner, new("signer", "account.sops.yaml#sign"), new("database-key", "account.sops.yaml#db"),
            fault == "no-oidc" ? null : new("federation", "account.sops.yaml#providers"), languages, consumer);
        var uri = new Uri(fault switch { "http" => "http://remote.example.test/", "url-path" => "https://archive.example.test/extra", _ => "https://archive.example.test/" });
        var archive = new PaperlessService("docs", "example-1", "/srv/archive", library, new("example-net", 8910), uri, settings);
        var name = fault switch { "db-collision" => "docs-db", "broker-collision" => "docs-broker", "user-collision" => "docs-db-user", _ => "metrics" };
        var colocated = new VictoriaMetricsService(name, archive.Host, "/srv/metrics", 2);
        var site = fault == "other-library"
            ? InventoryFixture.WithServices(archive, archive with { Id = "other", StorageRoot = "/srv/other", Library = library with { Root = library.Root + "/child" } })
            : InventoryFixture.WithServices(colocated, archive);

        // Act
        if (fault is "stage-overlap" or "state-overlap")
        {
            var access = new ManagementSsh("example-net", 22, "operator", "pins/host", "SITE_KEY");
            var management = new HostManagement(access, "documents", fault == "stage-overlap" ? root + "/stage" : "/srv/stage",
                fault == "state-overlap" ? root + "/state" : "/srv/deployment");
            site = site with { Hosts = [site.Hosts[0] with { Management = management }] };
        }

        // Assert
        InventoryValidator.Validate(site).ShouldBeAcceptedWhen(allowed);
    }
}
