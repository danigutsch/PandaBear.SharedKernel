namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Names the outcomes that several Home Assistant tests expect.</summary>
internal static class HomeAssistantShouldExtensions
{
    /// <summary>Asserts that the command exited 2 because the site declaration is invalid.</summary>
    /// <param name="result">The exit code and transcript of the command.</param>
    public static void ShouldRejectTheDeclaration(this (int ExitCode, string Output) result)
    {
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("Invalid Home Assistant site declaration.", StringComparison.Ordinal);
    }

    /// <summary>Asserts that no configuration was staged and the appliance was not restarted.</summary>
    /// <param name="core">The appliance core.</param>
    public static void ShouldHaveStagedNothingAndNotRestarted(this FakeHomeAssistantCore core)
    {
        core.Staged.ShouldBeEmpty();
        core.RestartCalls.ShouldBe(0);
    }

    /// <summary>Asserts that the appliance received no request and no credential was read.</summary>
    /// <param name="fixture">The fixture that ran the command.</param>
    public static void ShouldNotHaveBeenContacted(this HomeAssistantApplianceFixture fixture)
    {
        fixture.Appliance.Requests.ShouldBeEmpty();
        fixture.SecretReads.ShouldBeEmpty();
    }
}
