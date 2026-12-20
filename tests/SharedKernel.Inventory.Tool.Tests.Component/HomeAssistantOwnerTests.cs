namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Exercises owner confirmation and the location update against a real loopback WebSocket peer.</summary>
public sealed class HomeAssistantOwnerTests
{
    private const string Owner = """{"id":1,"type":"result","success":true,"result":{"is_owner":true}}""";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Confirms_the_authenticated_owner_before_any_requested_location_update(bool update)
    {
        // Act
        var (refused, messages) = await HomeAssistantOwnerPeer.Exchange(update, "auth_ok", Owner, """{"id":2,"type":"result","success":true,"result":{}}""");

        // Assert
        refused.ShouldBeFalse();
        messages[0].ToJsonString().ShouldBe("""{"type":"auth","access_token":"fixture-grant"}""");
        messages[1].ToJsonString().ShouldBe("""{"id":1,"type":"auth/current_user"}""");
        messages.Count.ShouldBe(update ? 3 : 2);
        if (update)
        {
            messages[2].ToJsonString().ShouldBe(
                """{"latitude":42.34567,"longitude":-98.45678,"elevation":35,"country":"US","time_zone":"America/Chicago","id":2,"type":"config/core/update"}""");
        }
    }

    [Theory]
    [InlineData("auth_invalid", Owner, 1)]
    [InlineData("auth_ok", """{"id":1,"type":"result","success":true,"result":{"is_owner":false}}""", 2)]
    [InlineData("auth_ok", """{"id":1,"type":"result","success":false,"error":{"code":"unauthorized","message":"untrusted"}}""", 2)]
    public async Task A_refused_login_or_an_ordinary_account_never_receives_the_location(string greeting, string user, int expected)
    {
        // Act
        var (refused, messages) = await HomeAssistantOwnerPeer.Exchange(true, greeting, user, null);

        // Assert
        refused.ShouldBeTrue();
        messages.Count.ShouldBe(expected);
        messages.Select(message => message.ToJsonString()).ShouldNotContain(text => text.Contains("config/core/update", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_refused_location_update_is_reported_to_the_caller()
    {
        // Act
        var (refused, messages) = await HomeAssistantOwnerPeer.Exchange(true, "auth_ok", Owner,
            """{"id":2,"type":"result","success":false,"error":{"code":"invalid_format","message":"untrusted"}}""");

        // Assert
        refused.ShouldBeTrue();
        messages.Count.ShouldBe(3);
    }
}
