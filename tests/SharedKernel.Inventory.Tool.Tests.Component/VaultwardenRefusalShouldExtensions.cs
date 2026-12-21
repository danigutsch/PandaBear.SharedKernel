namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Assertions on refused <c>vaultwarden sync</c> commands.</summary>
internal static class VaultwardenRefusalShouldExtensions
{
    /// <summary>Verifies exit code 2, the reason in the transcript and that the server received no request.</summary>
    /// <param name="result">The recorded outcome.</param>
    /// <param name="fixture">The fixture that ran the command.</param>
    /// <param name="reason">Text that the transcript must contain, compared ordinally.</param>
    public static void ShouldBeRefusedBeforeContact(this (int ExitCode, string Output) result, VaultwardenFixture fixture, string reason)
    {
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain(reason, StringComparison.Ordinal);
        fixture.Server.Requests.ShouldBeEmpty();
    }

    /// <summary>Verifies that the store failed its recipient check and no value was read from it.</summary>
    /// <param name="result">The recorded outcome.</param>
    /// <param name="fixture">The fixture that ran the command.</param>
    public static void ShouldRefuseForRecipientCheck(this (int ExitCode, string Output) result, VaultwardenFixture fixture)
    {
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("recipient check", StringComparison.Ordinal);
        fixture.StoreReads.ShouldBe(0);
    }
}
