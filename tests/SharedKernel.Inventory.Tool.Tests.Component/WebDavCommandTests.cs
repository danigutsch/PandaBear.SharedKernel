namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Exercises the normal operator entry point for WebDAV readback.</summary>
public sealed class WebDavCommandTests
{
    [Fact]
    public async Task The_operator_can_select_a_collection_and_reference_each_accounts_token()
    {
        // Act
        var (exit, output, error) = await InventoryCommandHarness.Invoke("webdav", "verify", "--help");

        // Assert
        exit.ShouldBe(0, error);
        output.ShouldContain("--collection", StringComparison.Ordinal);
        output.ShouldContain("--account", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("fallback")]
    public async Task Each_account_replaces_an_existing_object_and_leaves_the_store_empty(string scenario)
    {
        // Arrange
        using var store = new WebDavStore(scenario);

        // Act
        var (exit, output, error) = await store.Run(["--account", "first=ONE", "--account", "second=TWO"], "https://store.example:8443/other/path/");

        // Assert
        exit.ShouldBe(0, error);
        store.Remaining.ShouldBeEmpty();
        output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length.ShouldBe(2);
        store.Written.Select(Convert.ToHexString).Distinct().Count().ShouldBe(4);
        store.Requests[0].Authorization.ShouldBeNull();
        store.Requests.Skip(1).All(r => r.Authorization is not null).ShouldBeTrue();
        store.Requests.All(r => r.Address.AbsoluteUri.StartsWith("https://store.example:8443/other/path/", StringComparison.Ordinal)).ShouldBeTrue();
        store.Requests.Count(r => r.Method == "MOVE").ShouldBe(scenario == "fallback" ? 4 : 2);
    }

    [Theory]
    [InlineData("public", "401", 0)]
    [InlineData("challenge-error", "401", 0)]
    [InlineData("unauthorized", "207", 0)]
    [InlineData("denied-put", "PUT", 0)]
    [InlineData("collision", "PUT", 1)]
    [InlineData("unknown-foreign", "Cleanup", 1)]
    [InlineData("lost-put", "interrupted", 0)]
    [InlineData("lost-move", "interrupted", 0)]
    [InlineData("no-move", "MOVE", 0)]
    [InlineData("stale", "exact bytes", 0)]
    [InlineData("oversize", "exact bytes", 0)]
    [InlineData("empty", "exact bytes", 0)]
    [InlineData("missing-move", "exact bytes", 0)]
    [InlineData("lost-get", "interrupted", 0)]
    [InlineData("body-error", "interrupted", 0)]
    [InlineData("deadline", "interrupted", 0)]
    [InlineData("delete-fails", "Cleanup", 1)]
    [InlineData("delete-interrupted", "Cleanup", 1)]
    [InlineData("ignored-delete", "Cleanup", 1)]
    public async Task Every_native_readback_and_cleanup_controls_the_exit(string scenario, string diagnostic, int remaining)
    {
        // Arrange
        using var store = new WebDavStore(scenario);

        // Act
        var (exit, _, error) = await store.Run();

        // Assert
        exit.ShouldBe(1);
        error.ShouldContain(diagnostic, StringComparison.Ordinal);
        error.ShouldNotContain("generated:token", StringComparison.Ordinal);
        error.ShouldNotContain("private", StringComparison.Ordinal);
        store.Remaining.Count.ShouldBe(remaining);
    }

    [Fact]
    public async Task A_missing_credential_does_not_skip_the_other_accounts_readback()
    {
        // Arrange
        using var store = new WebDavStore();

        // Act
        var (exit, output, error) = await store.Run(["--account", "first=UNREADABLE", "--account", "second=SECOND"]);

        // Assert
        exit.ShouldBe(1);
        output.ShouldContain("second", StringComparison.Ordinal);
        error.ShouldContain("first", StringComparison.Ordinal);
        store.Written.Count.ShouldBe(2);
    }

    [Theory]
    [InlineData("http://store.example/")]
    [InlineData("https://user:token@store.example/")]
    [InlineData("https://store.example/path")]
    [InlineData("https://store.example/?query")]
    [InlineData("https://store.example/#part")]
    public async Task Invalid_collections_send_no_credential_or_traffic(string value)
    {
        // Arrange
        using var store = new WebDavStore();

        // Act
        var (exit, _, _) = await store.Run(collection: value);

        // Assert
        exit.ShouldBe(2);
        store.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("missing")]
    [InlineData(":invalid=OTHER")]
    [InlineData("a\rb=OTHER")]
    [InlineData("more=")]
    [InlineData("more=3variable")]
    [InlineData("more=some-dash")]
    [InlineData("more=REFERENCE")]
    [InlineData("test=OTHER")]
    public async Task Invalid_or_duplicated_accounts_are_refused_before_any_request(string reference)
    {
        // Arrange
        using var store = new WebDavStore();

        // Act
        var (exit, _, _) = await store.Run(["--account", "test=REFERENCE", "--account", reference]);

        // Assert
        exit.ShouldBe(2);
        store.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(0.75, 0)]
    [InlineData(3601, 0)]
    [InlineData(0, 2)]
    [InlineData(-1, 2)]
    [InlineData(double.NaN, 2)]
    [InlineData(double.PositiveInfinity, 2)]
    [InlineData(uint.MaxValue, 2)]
    public async Task Finite_fractional_deadlines_match_the_operator_contract(double seconds, int expected)
    {
        // Arrange
        using var store = new WebDavStore();

        // Act
        var (exit, _, _) = await store.Run(timeout: seconds);

        // Assert
        exit.ShouldBe(expected);
        if (expected == 0)
        {
            store.Requests.ShouldNotBeEmpty();
        }
        else
        {
            store.Requests.ShouldBeEmpty();
        }
    }

    [Fact]
    public async Task Caller_cancellation_preserves_the_signal_and_verifies_cleanup_of_both_names()
    {
        // Arrange
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        using var store = new WebDavStore(caller: caller);
        using var http = new HttpClient(store);
        var client = new WebDavClient(http, TimeSpan.FromSeconds(5), new System.Net.Http.Headers.AuthenticationHeaderValue("Basic", "Zml4dHVyZQ=="));

        // Act
        Func<Task> read = async () => await WebDavReadback.Verify(client, new Uri("https://store.example/dav/"), caller.Token);

        // Assert
        await read.ShouldThrowAssignableTo<OperationCanceledException>();

        store.Remaining.ShouldBeEmpty();
        store.Requests.Count(r => r.Method == "DELETE").ShouldBe(2);
    }
}
