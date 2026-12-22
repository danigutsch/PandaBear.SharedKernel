using AngleSharp.Dom;

namespace SharedKernel.Blazor.Site.Tests;

/// <summary>Expectations that several site component tests share.</summary>
internal static class SiteShouldExtensions
{
    /// <summary>Asserts that the element carries the caller's class <c>extra</c> and attribute <c>data-test="x"</c>.</summary>
    /// <param name="element">The element the extra attributes belong on.</param>
    public static void ShouldCarryExtraClassAndAttribute(this IElement element)
    {
        BunitElementAssertions.HasClass(element.ClassList, "extra");
        element.GetAttribute("data-test").ShouldBe("x");
    }

    /// <summary>Asserts that the image loads eagerly with a high fetch priority.</summary>
    /// <param name="image">The image element.</param>
    public static void ShouldLoadFirst(this IElement image)
    {
        image.GetAttribute("loading").ShouldBe("eager");
        image.GetAttribute("fetchpriority").ShouldBe("high");
    }
}
