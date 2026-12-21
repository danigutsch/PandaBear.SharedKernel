using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Names the outcomes that several heartbeat tests expect.</summary>
internal static class HeartbeatShouldExtensions
{
    /// <summary>Asserts that the command exited 2 and reported that delivery is unproven.</summary>
    /// <param name="result">The outcome of the command.</param>
    public static void ShouldBeUnprovenDelivery(this (int Exit, JsonObject? Report, string Error) result)
    {
        result.Exit.ShouldBe(2);
        result.Report!["Error"]!.GetValue<string>().ShouldBe("delivery_unproven");
    }

    /// <summary>Asserts that the command exited 2 and reported that it was not successful.</summary>
    /// <param name="result">The outcome of the command.</param>
    public static void ShouldReportNotOk(this (int Exit, JsonObject? Report, string Error) result)
    {
        result.Exit.ShouldBe(2);
        result.Report!["Ok"]!.GetValue<bool>().ShouldBeFalse();
    }

    /// <summary>Asserts that the command exited 2 and the server received no request.</summary>
    /// <param name="result">The outcome of the command.</param>
    /// <param name="fixture">The fixture that ran the command.</param>
    public static void ShouldRefuseWithoutSending(this (int Exit, JsonObject? Report, string Error) result, HeartbeatFixture fixture)
    {
        result.Exit.ShouldBe(2);
        fixture.Server.Requests.ShouldBeEmpty();
    }
}
