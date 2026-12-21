namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Names the outcomes that several Forgejo tests expect.</summary>
internal static class ForgejoShouldExtensions
{
    private static readonly string[] AccountOnly = ["GET /api/v1/user"];

    /// <summary>Asserts that the command exited 2 because the instance did not confirm what the tool needed.</summary>
    /// <param name="result">The exit code and transcript of the command.</param>
    public static void ShouldNotHaveConfirmed(this (int ExitCode, string Output) result)
    {
        result.ExitCode.ShouldBe(2, result.Output);
        result.Output.ShouldContain("did not confirm", StringComparison.Ordinal);
    }

    /// <summary>Asserts that the command exited 2 with exactly the refusal and asked the instance for nothing but the account of the token.</summary>
    /// <param name="result">The exit code and transcript of the command.</param>
    /// <param name="fixture">The fixture that ran the command.</param>
    /// <param name="refusal">The complete refusal, without surrounding white space.</param>
    public static void ShouldRefuseBeforeAnyOtherRequest(this (int ExitCode, string Output) result, ForgejoFixture fixture, string refusal)
    {
        result.ExitCode.ShouldBe(2);
        result.Output.Trim().ShouldBe(refusal);
        fixture.Forge.ShouldHaveBeenAskedOnlyForTheAccount();
    }

    /// <summary>Asserts that the only request was the one for the account of the token.</summary>
    /// <param name="forge">The instance.</param>
    public static void ShouldHaveBeenAskedOnlyForTheAccount(this FakeForgejo forge) =>
        forge.Requests.Select(static r => r.Method + " " + r.Path).ShouldBe(AccountOnly);
}
