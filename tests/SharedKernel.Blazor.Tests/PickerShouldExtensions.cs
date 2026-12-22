using Microsoft.AspNetCore.Components;

namespace SharedKernel.Blazor.Tests;

/// <summary>Assertions on a rendered image picker, on its own or inside the parent that binds it.</summary>
internal static class PickerShouldExtensions
{
    /// <summary>Asserts the text of the status region.</summary>
    /// <param name="cut">The rendered picker.</param>
    /// <param name="announcement">The expected text, without surrounding white space.</param>
    public static void ShouldAnnounce(this IRenderedComponent<IComponent> cut, string announcement) =>
        cut.Find($"#{PickerRendering.Id}-status").TextContent.Trim().ShouldBe(announcement);

    /// <summary>Asserts the labels of the chosen images of the page shown, in order.</summary>
    /// <param name="cut">The rendered picker.</param>
    /// <param name="labels">The expected labels.</param>
    public static void ShouldShowChosen(this IRenderedComponent<IComponent> cut, params string[] labels) =>
        cut.FindAll($"#{PickerRendering.Id} ol li span").Select(label => label.TextContent).ShouldBe(labels);

    /// <summary>Asserts that the find button says the search is open.</summary>
    /// <param name="cut">The rendered picker.</param>
    public static void ShouldHaveSearchExpanded(this IRenderedComponent<IComponent> cut) =>
        cut.Find($"#{PickerRendering.Id}-find").GetAttribute("aria-expanded").ShouldBe("true");

    /// <summary>Asserts that the find button says the search is closed.</summary>
    /// <param name="cut">The rendered picker.</param>
    public static void ShouldHaveSearchCollapsed(this IRenderedComponent<IComponent> cut) =>
        cut.Find($"#{PickerRendering.Id}-find").GetAttribute("aria-expanded").ShouldBe("false");
}
