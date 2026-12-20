using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves how the tool treats a server answer that has the wrong shape in a place that a real server never leaves empty, and how it behaves with its default transport and default store.</summary>
public sealed class VaultwardenShapeTests
{
    [Fact]
    public async Task A_profile_without_an_account_identifier_is_refused()
    {
        // Arrange
        using var f = new VaultwardenFixture();

        // Act, Assert
        (await f.Run("apply")).ExitCode.ShouldBe(0);
        f.Rewrite = (path, body) =>
        {
            if (path.StartsWith("api/sync", StringComparison.Ordinal) && body?["profile"] is JsonObject profile)
            {
                profile["id"] = null;
            }

            return body;
        };
        await f.Expect("plan", 2, "The server did not confirm the declared state: The server's profile holds no account id.\n");
    }

    [Theory]
    [InlineData("text-instead-of-a-list", "PENDING organization 'Home': create\n", 0)]
    [InlineData("nameless-entry", "OK organization 'Home'\nOK collection 'Shared'\nOK item 'alpha token'\nOK item 'beta login'\n", 0)]
    [InlineData("role-not-a-number", "OK organization 'Home'\nOK collection 'Shared'\nOK item 'alpha token'\nOK item 'beta login'\n", 0)]
    public async Task An_organization_list_of_an_unexpected_shape_is_read_without_guessing(string shape, string expected, int exit)
    {
        // Arrange
        using var f = new VaultwardenFixture();

        // Act, Assert
        (await f.Run("apply")).ExitCode.ShouldBe(0);
        f.Rewrite = (path, body) =>
        {
            if (!path.StartsWith("api/sync", StringComparison.Ordinal) || body?["profile"] is not JsonObject profile)
            {
                return body;
            }

            switch (shape)
            {
                case "text-instead-of-a-list":
                    profile["organizations"] = "x";
                    break;
                case "nameless-entry":
                    profile["organizations"]!.AsArray().Insert(0, new JsonObject { ["id"] = "other" });
                    break;
                default:
                    profile["organizations"]![0]!["type"] = "owner";
                    break;
            }

            return body;
        };
        await f.Expect("plan", exit, expected);
    }

    [Fact]
    public async Task A_created_organization_without_an_identifier_is_refused()
    {
        // Arrange
        using var f = new VaultwardenFixture();
        f.Rewrite = (path, body) => path == "api/organizations" ? new JsonObject() : body;

        // Act
        await f.Expect("apply", 2, "CONVERGED account registered\nThe server did not confirm the declared state: The server created no organization.\n");
    }

    [Theory]
    [InlineData("no-list")]
    [InlineData("deleted")]
    public async Task An_item_list_that_is_not_a_list_is_refused_and_a_deleted_item_does_not_count(string shape)
    {
        // Arrange
        using var f = new VaultwardenFixture();

        // Act, Assert
        (await f.Run("apply")).ExitCode.ShouldBe(0);
        f.Rewrite = (path, body) =>
        {
            if (path != "api/ciphers/organization-details")
            {
                return body;
            }

            if (shape == "no-list")
            {
                return new JsonObject();
            }

            foreach (var cipher in body!["data"]!.AsArray().OfType<JsonObject>())
            {
                cipher["deletedDate"] = "2026-01-01T00:00:00Z";
            }

            return body;
        };
        await f.Expect("plan", shape == "no-list" ? 2 : 0, shape == "no-list"
            ? "OK organization 'Home'\nOK collection 'Shared'\nThe server did not confirm the declared state: The item list is malformed.\n"
            : "OK organization 'Home'\nOK collection 'Shared'\nPENDING item 'alpha token': create\nPENDING item 'beta login': create\n");
    }

    [Fact]
    public async Task The_default_transport_is_used_when_none_is_supplied_and_a_refused_connection_stops_the_run()
    {
        // Arrange
        using var f = new VaultwardenFixture();
        var path = Path.Join(f.Directory, "private-vault.yml");
        await File.WriteAllTextAsync(path, VaultwardenFixture.Declaration.Replace("https://vault.example.test", "http://127.0.0.1:1", StringComparison.Ordinal), TestContext.Current.CancellationToken);
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var io = new System.CommandLine.InvocationConfiguration { Output = output, Error = error };
        var worker = new VaultwardenOperator(null, static _ => "master", (_, reference, _, _) => Task.FromResult(Results.Result.Ok(Secrets.SecretBytes.CopyOf(System.Text.Encoding.UTF8.GetBytes("value-of-" + reference)))));

        // Act
        var exit = await worker.Run(io, "plan", new VaultwardenRequest(path, f.Directory, null, null), TestContext.Current.CancellationToken);

        // Assert
        exit.ShouldBe(2);
        error.ToString().ShouldBe("The server did not answer as expected (status 0); stopped without further changes.\n");
    }

    [Fact]
    public async Task The_default_store_refuses_a_run_that_names_no_age_identity()
    {
        // Arrange
        using var f = new VaultwardenFixture();
        var path = Path.Join(f.Directory, "private-vault.yml");
        await File.WriteAllTextAsync(path, VaultwardenFixture.Declaration, TestContext.Current.CancellationToken);
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var io = new System.CommandLine.InvocationConfiguration { Output = output, Error = error };

        // Act
        var exit = await new VaultwardenOperator(null, static _ => "master").Run(io, "plan", new VaultwardenRequest(path, f.Directory, null, null), TestContext.Current.CancellationToken);

        // Assert
        exit.ShouldBe(2);
        error.ToString().ShouldBe("The value of item 'alpha token' could not be read from the encrypted store, is empty or is not UTF-8 text; nothing was sent.\n");
    }

    [Theory]
    [InlineData("api/sync", "answer", 2, "The server did not confirm the declared state: The server's profile holds no account id.\n")]
    [InlineData("api/sync", "profile", 2, "The server did not confirm the declared state: The server's profile holds no account id.\n")]
    [InlineData("api/ciphers/organization-details", "answer", 2, "OK organization 'Home'\nOK collection 'Shared'\nThe server did not confirm the declared state: The item list is malformed.\n")]
    [InlineData("api/ciphers/organization-details", "collections", 0, "OK organization 'Home'\nOK collection 'Shared'\nPENDING item 'alpha token': create\nPENDING item 'beta login': create\n")]
    [InlineData("api/organizations/", "answer", 2, "OK organization 'Home'\nThe server did not confirm the declared state: The collection list is malformed.\n")]
    public async Task An_answer_that_is_not_an_object_or_lacks_its_key_is_refused_or_read_as_empty(string route, string shape, int exit, string expected)
    {
        // Arrange
        using var f = new VaultwardenFixture();

        // Act, Assert
        (await f.Run("apply")).ExitCode.ShouldBe(0);
        f.Rewrite = (path, body) =>
        {
            if (!path.StartsWith(route, StringComparison.Ordinal) || (route == "api/organizations/" && !path.EndsWith("/collections", StringComparison.Ordinal)))
            {
                return body;
            }

            switch (shape)
            {
                case "answer":
                    return new JsonArray();
                case "profile":
                    body!.AsObject().Remove("profile");
                    return body;
                default:
                    foreach (var cipher in body!["data"]!.AsArray().OfType<JsonObject>())
                    {
                        cipher.Remove("collectionIds");
                    }

                    return body;
            }
        };
        await f.Expect("plan", exit, expected);
    }

    [Theory]
    [InlineData("api/organizations", "CONVERGED account registered\nThe server did not confirm the declared state: The server created no organization.\n")]
    public async Task A_creation_that_the_server_answers_with_a_list_is_refused(string route, string expected)
    {
        // Arrange
        using var f = new VaultwardenFixture();
        f.Rewrite = (path, body) => path == route || (route.EndsWith("/collections", StringComparison.Ordinal) && path.EndsWith("/collections", StringComparison.Ordinal) && body?["id"] is not null) ? new JsonArray() : body;

        // Act
        await f.Expect("apply", 2, expected);
    }

    [Fact]
    public async Task An_account_key_of_the_wrong_type_is_refused_as_missing()
    {
        // Arrange
        using var f = new VaultwardenFixture();

        // Act, Assert
        (await f.Run("apply")).ExitCode.ShouldBe(0);
        f.Rewrite = (path, body) =>
        {
            if (path == "identity/connect/token" && body is JsonObject answer)
            {
                answer["Key"] = 5;
            }

            return body;
        };
        await f.Expect("plan", 2, "The server did not confirm the declared state: The server's answer holds no account keys.\n");
    }

    [Fact]
    public async Task A_collection_that_the_server_answers_with_a_list_is_refused()
    {
        // Arrange
        using var f = new VaultwardenFixture();

        // Act, Assert
        (await f.Run("apply")).ExitCode.ShouldBe(0);
        f.Rewrite = (path, body) => path.EndsWith("/collections", StringComparison.Ordinal) && body?["id"] is not null ? new JsonArray() : body;
        await f.Expect("apply", VaultwardenSites.With("collection: Shared", "collection: Other"), 2, "OK organization 'Home'\nThe server did not confirm the declared state: The server created no collection.\n");
    }
}
