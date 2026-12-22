using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Assertions on refused <c>metrics record-run</c> commands.</summary>
internal static class RecordRunShouldExtensions
{
    /// <summary>Verifies exit code 2 and that nothing was pushed to the store.</summary>
    /// <param name="result">The recorded outcome.</param>
    /// <param name="fixture">The fixture that ran the command.</param>
    public static void ShouldBeRefusedWithoutPushing(this (int Exit, JsonObject? Report, string Error) result, RecordRunFixture fixture)
    {
        result.Exit.ShouldBe(2);
        fixture.Store.Requests.ShouldBeEmpty();
    }

    /// <summary>Verifies exit code 2, the reason on standard error and that nothing was pushed to the store.</summary>
    /// <param name="result">The recorded outcome.</param>
    /// <param name="fixture">The fixture that ran the command.</param>
    /// <param name="reason">Text that standard error must contain, compared ordinally.</param>
    public static void ShouldBeRefusedWithoutPushing(this (int Exit, JsonObject? Report, string Error) result, RecordRunFixture fixture, string reason)
    {
        result.Exit.ShouldBe(2);
        result.Error.ShouldContain(reason, StringComparison.Ordinal);
        fixture.Store.Requests.ShouldBeEmpty();
    }

    /// <summary>Verifies exit code 2 and that nothing was pushed to the store or written to the state file.</summary>
    /// <param name="result">The recorded outcome.</param>
    /// <param name="fixture">The fixture that ran the command.</param>
    public static void ShouldBeRefusedBeforeRecording(this (int Exit, JsonObject? Report, string Error) result, RecordRunFixture fixture)
    {
        result.Exit.ShouldBe(2);
        fixture.Store.Requests.ShouldBeEmpty();
        File.Exists(fixture.StatePath).ShouldBeFalse();
    }

    /// <summary>Verifies exit code 2, the reason on standard error and that nothing was pushed or written.</summary>
    /// <param name="result">The recorded outcome.</param>
    /// <param name="fixture">The fixture that ran the command.</param>
    /// <param name="reason">Text that standard error must contain, compared ordinally.</param>
    public static void ShouldBeRefusedBeforeRecording(this (int Exit, JsonObject? Report, string Error) result, RecordRunFixture fixture, string reason)
    {
        result.Exit.ShouldBe(2);
        result.Error.ShouldContain(reason, StringComparison.Ordinal);
        fixture.Store.Requests.ShouldBeEmpty();
        File.Exists(fixture.StatePath).ShouldBeFalse();
    }
}
