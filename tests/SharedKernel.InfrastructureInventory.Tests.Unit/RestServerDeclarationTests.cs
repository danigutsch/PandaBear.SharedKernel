namespace SharedKernel.InfrastructureInventory.Tests.Unit;

/// <summary>Exercises the uniqueness of the REST accounts, their encrypted selectors and the site listener.</summary>
public sealed class RestServerDeclarationTests
{
    private static readonly RestServerAccount Archivist = new("archivist", new ServicePassword("archive-verifier", "account.sops.yaml#one"));
    private static readonly RestServerAccount Laptop = new("laptop", new ServicePassword("laptop-verifier", "account.sops.yaml#two"));

    [Theory]
    [InlineData("valid", true)]
    [InlineData("empty", false)]
    [InlineData("name", false)]
    [InlineData("namespace", false)]
    [InlineData("parameter", false)]
    [InlineData("selector", false)]
    [InlineData("file", false)]
    [InlineData("port", false)]
    public void Requires_distinct_verifiers_and_valid_repository_names(string scenario, bool valid)
    {
        // Arrange
        var second = scenario switch
        {
            "name" => Laptop with { Username = "a/b" },
            "namespace" => Laptop with { Username = Archivist.Username },
            "parameter" => Laptop with { Hash = Laptop.Hash with { Parameter = Archivist.Hash.Parameter } },
            "selector" => Laptop with { Hash = Laptop.Hash with { Secret = Archivist.Hash.Secret } },
            "file" => Laptop with { Hash = Laptop.Hash with { Secret = "unclaimed.sops.yaml#one" } },
            _ => Laptop
        };
        var service = new RestServerService("archive", "example-1", "/srv/archives", scenario == "empty" ? [] : [Archivist, second])
        {
            Http = new ServiceHttpEndpoint("example-net", scenario == "port" ? 0 : 8301)
        };

        // Act, Assert
        InventoryValidator.Validate(InventoryFixture.WithServices(service)).ShouldBeAcceptedWhen(valid);
    }
}
