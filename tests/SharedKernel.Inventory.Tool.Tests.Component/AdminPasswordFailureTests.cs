namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Pins the exact words and exit codes of the password operator when it cannot start or cannot trust the answer.</summary>
public sealed class AdminPasswordFailureTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task An_unset_or_empty_desired_reference_stops_before_any_request(string? value)
    {
        using var fixture = new AdminPasswordFixture(AdminPasswordFixture.Old);
        fixture.Environment["TECHNITIUM_NEW_PASSWORD"] = value;

        var result = await fixture.Run("apply");

        result.Exit.ShouldBe(2);
        result.Output.ShouldBe(string.Empty);
        result.Error.ShouldBe("The reference of the desired password is unset or empty.\n");
        fixture.Server.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"status":"ok"}""")]
    public async Task An_unrecognisable_answer_is_reported_with_advice_and_proves_nothing(string loginBody)
    {
        using var fixture = new AdminPasswordFixture(AdminPasswordFixture.Old) { Server = { LoginBody = loginBody } };

        var result = await fixture.Run("verify");

        result.Exit.ShouldBe(2);
        result.Output.ShouldBe(string.Empty);
        result.Error.ShouldBe("UNPROVEN Technitium did not give a recognisable answer. Check the server and whether the password was changed before retrying.\n");
    }
}
