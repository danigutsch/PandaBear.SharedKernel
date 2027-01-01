namespace SharedKernel.InfrastructureInventory.Tests.Unit;

/// <summary>Validates ownership of resources, identities and portable blueprint paths.</summary>
public sealed class AuthentikDeclarationTests
{
    [Theory]
    [InlineData("active", true)]
    [InlineData("standby", true)]
    [InlineData("zero", false)]
    [InlineData("ambiguous-id", false)]
    [InlineData("remote-http", false)]
    [InlineData("origin-path", false)]
    [InlineData("email", false)]
    [InlineData("username", false)]
    [InlineData("missing-db", false)]
    [InlineData("wrong-host", false)]
    [InlineData("variable-name", false)]
    [InlineData("variable-short", false)]
    [InlineData("variable-case", false)]
    [InlineData("reserved", false)]
    [InlineData("same-secret", false)]
    [InlineData("missing-token", false)]
    [InlineData("absent-blueprint", false)]
    [InlineData("blueprint-path", false)]
    [InlineData("blueprint-digest", false)]
    [InlineData("duplicate-file", false)]
    [InlineData("no-client", false)]
    [InlineData("duplicate-client", false)]
    [InlineData("callback", false)]
    [InlineData("worker-collision", false)]
    [InlineData("worker-name-taken", false)]
    public void Separates_roles_and_requires_verifiable_inputs(string scenario, bool valid)
    {
        // Arrange
        var origin = new Uri(scenario switch { "remote-http" => "http://identity.example.test/", "origin-path" => "https://identity.example.test/path", _ => "https://identity.example.test/" });
        var service = new AuthentikService("id", "example-1", "/srv/id", scenario == "missing-db" ? "missing" : "data", new("example-net", 9300), origin, AuthentikPolicies.Create(scenario))
        {
            StandbySystemIdentifier = scenario switch { "standby" => "51928374", "zero" => "0", "ambiguous-id" => "0100", _ => null }
        };
        var db = new PostgresService("data", scenario == "wrong-host" ? "elsewhere" : "example-1", "/srv/db", "lab", "db-secret", "account.sops.yaml#db");
        var namesake = new VictoriaMetricsService("id-worker", "example-1", "/srv/metrics", 1);

        // Act
        var site = scenario switch
        {
            "worker-collision" => InventoryFixture.WithServices(service, db, namesake),
            "worker-name-taken" => InventoryFixture.WithServices(namesake, db, service),
            _ => InventoryFixture.WithServices(db, service)
        };

        // Assert
        InventoryValidator.Validate(site).ShouldBeAcceptedWhen(valid);
    }
}
