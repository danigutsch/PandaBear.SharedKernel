using Microsoft.AspNetCore.Components;

namespace SharedKernel.Blazor.Tests;

/// <summary>Assertions on a rendered upload status.</summary>
internal static class UploadStatusShouldExtensions
{
    /// <summary>Asserts that the component focused exactly one element, the region with the given element reference.</summary>
    /// <param name="interop">The JavaScript interop of the test context.</param>
    /// <param name="regionReference">The element reference of the region, read before it changed.</param>
    public static void ShouldHaveFocusedRegion(this BunitJSInterop interop, string? regionReference) =>
        interop.VerifyFocusAsyncInvoke(1)[0].Arguments[0].ShouldBeOfType<ElementReference>().Id.ShouldBe(regionReference);

    /// <summary>Asserts the accessible name of the progress bar.</summary>
    /// <param name="cut">The rendered component.</param>
    /// <param name="label">The expected name.</param>
    public static void ShouldLabelProgress(this IRenderedComponent<UploadStatus> cut, string label) =>
        cut.Find("progress").GetAttribute("aria-label").ShouldBe(label);

    /// <summary>Asserts the accessible name of the cancel button.</summary>
    /// <param name="cut">The rendered component.</param>
    /// <param name="label">The expected name.</param>
    public static void ShouldLabelCancel(this IRenderedComponent<UploadStatus> cut, string label) =>
        cut.Find("button").GetAttribute("aria-label").ShouldBe(label);
}
