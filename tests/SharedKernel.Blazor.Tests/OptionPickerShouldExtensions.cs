namespace SharedKernel.Blazor.Tests;

/// <summary>Waits and assertions on the options a rendered option picker lists.</summary>
internal static class OptionPickerShouldExtensions
{
    /// <summary>Waits until the first search has listed the whole catalog after the empty option.</summary>
    /// <param name="cut">The rendered picker.</param>
    public static void WaitForCatalog(this IRenderedComponent<OptionPicker<int, PickerOption>> cut) =>
        cut.WaitForAssertion(() => cut.FindAll("#customer option").Count.ShouldBe(OptionPickerRendering.Catalog.Count + 1));

    /// <summary>Asserts the texts of the listed options, in order.</summary>
    /// <param name="cut">The rendered picker.</param>
    /// <param name="labels">The expected texts, the empty option's first.</param>
    public static void ShouldOffer(this IRenderedComponent<OptionPicker<int, PickerOption>> cut, params string[] labels) =>
        cut.FindAll("#customer option").Select(option => option.TextContent).ShouldBe(labels);
}
