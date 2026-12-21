namespace SharedKernel.InfrastructureInventory.Tests.Unit;

/// <summary>Validates ownership of resources, identities and portable blueprint paths.</summary>
public sealed class AuthentikDeclarationTests
{
    private static readonly ServicePassword Signing = new("signer", "account.sops.yaml#signing");
    private static readonly AuthentikBinding Admin = new("AK_ADMIN_PASSWORD", new("id-admin", "account.sops.yaml#password"));
    private static readonly AuthentikBinding Token = new("AK_ADMIN_TOKEN", new("id-token", "account.sops.yaml#token"));
    private static readonly AuthentikApplication Client = new("notebook", "notes", new Uri("https://client.example.test/return"));
    private static readonly AuthentikBlueprint Blueprint = new("identity/lab.yaml", new string('a', 64));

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
        var variable = scenario switch
        {
            "variable-name" => "AUTHENTIK_SECRET_KEY",
            "variable-short" => "AK_",
            "variable-case" => "AK_bad",
            "reserved" => "AK_ADMIN_EMAIL",
            _ => Token.Variable
        };
        var binding = Token with { Variable = variable, Password = scenario == "same-secret" ? Token.Password with { Secret = Signing.Secret } : Token.Password };
        var file = scenario switch
        {
            "blueprint-path" => Blueprint with { Path = "../other.yaml" },
            "blueprint-digest" => Blueprint with { Sha256 = "abc" },
            _ => Blueprint
        };
        var app = scenario == "callback" ? Client with { RedirectUri = new Uri("http://client.example.test/return") } : Client;
        var policy = new AuthentikConfiguration(scenario == "email" ? "none" : "owner@example.test", scenario == "username" ? " " : "operator-example", Signing,
            scenario == "missing-token" ? [Admin] : [Admin, binding], scenario == "absent-blueprint" ? [] : scenario == "duplicate-file" ? [file, file] : [file],
            scenario == "no-client" ? [] : scenario == "duplicate-client" ? [app, app] : [app]);
        var origin = new Uri(scenario switch { "remote-http" => "http://identity.example.test/", "origin-path" => "https://identity.example.test/path", _ => "https://identity.example.test/" });
        var service = new AuthentikService("id", "example-1", "/srv/id", scenario == "missing-db" ? "missing" : "data", new("example-net", 9300), origin, policy)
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
