using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;

namespace SharedKernel.AspNetCore.Authentication.Bff.Tests.Component;

/// <summary>
/// Tests the ticket store members the cookie handler calls: those without a cancellation token and those that receive the request.
/// </summary>
public sealed class ServerSideTicketStoreOverloadTests
{
    private readonly TicketStoreTestContext _context = new();

    [Fact]
    public async Task A_ticket_stored_without_a_cancellation_token_is_retrieved_without_one()
    {
        // Arrange
        var store = _context.CreateStore();
        Func<AuthenticationTicket, Task<string>> storeWithoutToken = store.StoreAsync;
        Func<string, Task<AuthenticationTicket?>> retrieveWithoutToken = store.RetrieveAsync;

        // Act
        var key = await storeWithoutToken(_context.CreateTicket("alice"));
        var retrieved = await retrieveWithoutToken(key);

        // Assert
        _context.Cache.Entries.ContainsKey(key).ShouldBeTrue();
        retrieved.ShouldNotBeNull().Principal.FindFirst("sub")!.Value.ShouldBe("alice");
    }

    [Fact]
    public async Task A_ticket_renewed_without_a_cancellation_token_replaces_the_stored_ticket()
    {
        // Arrange
        var store = _context.CreateStore();
        var key = await store.StoreAsync(_context.CreateTicket("alice"), TestContext.Current.CancellationToken);
        Func<string, AuthenticationTicket, Task> renewWithoutToken = store.RenewAsync;

        // Act
        await renewWithoutToken(key, _context.CreateTicket("bob"));

        // Assert
        var retrieved = await store.RetrieveAsync(key, TestContext.Current.CancellationToken);
        retrieved.ShouldNotBeNull().Principal.FindFirst("sub")!.Value.ShouldBe("bob");
    }

    [Fact]
    public async Task A_ticket_removed_without_a_cancellation_token_is_gone()
    {
        // Arrange
        var store = _context.CreateStore();
        var key = await store.StoreAsync(_context.CreateTicket("alice"), TestContext.Current.CancellationToken);
        Func<string, Task> removeWithoutToken = store.RemoveAsync;

        // Act
        await removeWithoutToken(key);

        // Assert
        _context.Cache.Entries.ContainsKey(key).ShouldBeFalse();
    }
    [Fact]
    public async Task A_ticket_stored_for_a_request_is_retrieved_for_a_request()
    {
        // Arrange
        var store = _context.CreateStore();
        var request = new DefaultHttpContext();

        // Act
        var key = await store.StoreAsync(_context.CreateTicket("alice"), request, TestContext.Current.CancellationToken);
        var retrieved = await store.RetrieveAsync(key, request, TestContext.Current.CancellationToken);

        // Assert
        _context.Cache.Entries.ContainsKey(key).ShouldBeTrue();
        retrieved.ShouldNotBeNull().Principal.FindFirst("sub")!.Value.ShouldBe("alice");
    }

    [Fact]
    public async Task A_ticket_renewed_for_a_request_replaces_the_stored_ticket()
    {
        // Arrange
        var store = _context.CreateStore();
        var key = await store.StoreAsync(_context.CreateTicket("alice"), TestContext.Current.CancellationToken);

        // Act
        await store.RenewAsync(key, _context.CreateTicket("bob"), new DefaultHttpContext(), TestContext.Current.CancellationToken);

        // Assert
        var retrieved = await store.RetrieveAsync(key, TestContext.Current.CancellationToken);
        retrieved.ShouldNotBeNull().Principal.FindFirst("sub")!.Value.ShouldBe("bob");
    }

    [Fact]
    public async Task A_ticket_removed_for_a_request_is_gone()
    {
        // Arrange
        var store = _context.CreateStore();
        var key = await store.StoreAsync(_context.CreateTicket("alice"), TestContext.Current.CancellationToken);

        // Act
        await store.RemoveAsync(key, new DefaultHttpContext(), TestContext.Current.CancellationToken);

        // Assert
        _context.Cache.Entries.ContainsKey(key).ShouldBeFalse();
    }
}
