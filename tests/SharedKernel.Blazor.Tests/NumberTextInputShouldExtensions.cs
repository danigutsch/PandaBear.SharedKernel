using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Forms;

namespace SharedKernel.Blazor.Tests;

/// <summary>Assertions on a rendered number text input.</summary>
internal static class NumberTextInputShouldExtensions
{
    /// <summary>Asserts the message shown for the field.</summary>
    /// <param name="cut">The rendered tree.</param>
    /// <param name="message">The expected message.</param>
    public static void ShouldShowFieldError(this IRenderedComponent<CascadingValue<EditContext>> cut, string message) =>
        cut.Find($"#{NumberTextInputRendering.InputId}-error").TextContent.ShouldBe(message);
}
