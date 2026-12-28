using Microsoft.AspNetCore.Components;

namespace SharedKernel.Blazor.Tests;

/// <summary>Tests the skip link.</summary>
[Testing.TestScope(Testing.TestScope.Unit)]
public sealed class SkipLinkTests : BunitContext
{
    [Fact]
    public void Link_points_at_the_default_main_target_with_the_supplied_label()
    {
        // Act
        var cut = Render<SkipLink>(parameters => parameters.AddChildContent("Skip to content"));

        // Assert
        var link = cut.Find("a");
        link.GetAttribute("href").ShouldBe("/#main-content");
        link.TextContent.ShouldBe("Skip to content");
        link.GetAttribute("class").ShouldBe("skip-link");
    }

    [Fact]
    public void Target_ID_and_extra_attributes_are_applied()
    {
        // Act
        var cut = Render<SkipLink>(parameters => parameters
            .Add(component => component.TargetId, "content")
            .AddUnmatched("data-test", "x")
            .AddUnmatched("id", "skip")
            .AddChildContent("Skip"));

        // Assert
        var link = cut.Find("a");
        link.GetAttribute("href").ShouldBe("/#content");
        link.GetAttribute("data-test").ShouldBe("x");
        link.GetAttribute("id").ShouldBe("skip");
        link.GetAttribute("class").ShouldBe("skip-link");
    }

    [Theory]
    [InlineData("class")]
    [InlineData("Class")]
    public void Extra_attributes_cannot_replace_the_target_or_the_class(string classAttribute)
    {
        // Act
        var cut = Render<SkipLink>(parameters => parameters
            .AddUnmatched("href", "https://evil.example")
            .AddUnmatched("target", "_blank")
            .AddUnmatched(classAttribute, "replaced")
            .AddChildContent("Skip"));

        // Assert
        var link = cut.Find("a");
        link.GetAttribute("href").ShouldBe("/#main-content");
        link.GetAttribute("target").ShouldBe("_top");
        link.GetAttribute("class").ShouldBe("skip-link");
        link.Attributes.Length.ShouldBe(3);
    }

    [Fact]
    public void Target_ID_is_escaped_in_the_fragment()
    {
        // Act
        var cut = Render<SkipLink>(parameters => parameters
            .Add(component => component.TargetId, "main content\"")
            .AddChildContent("Skip"));

        // Assert
        cut.Find("a").GetAttribute("href").ShouldBe("/#main%20content%22");
    }

    [Fact]
    public void Link_keeps_the_page_address_so_a_base_href_cannot_send_it_to_the_site_root()
    {
        // Arrange
        Services.GetRequiredService<NavigationManager>().NavigateTo("/orders/new?draft=1#old");

        // Act
        var cut = Render<SkipLink>(parameters => parameters.AddChildContent("Skip"));

        // Assert
        var link = cut.Find("a");
        link.GetAttribute("href").ShouldBe("/orders/new?draft=1#main-content");
        link.GetAttribute("target").ShouldBe("_top");
    }

    [Fact]
    public void Link_never_carries_the_scheme_or_host_of_the_request()
    {
        // Arrange
        var navigation = Services.GetRequiredService<NavigationManager>();
        navigation.NavigateTo("https://attacker.example/en/tours?x=1#old");

        // Act
        var cut = Render<SkipLink>(parameters => parameters.AddChildContent("Skip"));

        // Assert
        var href = cut.Find("a").GetAttribute("href");
        href.ShouldBe("/en/tours?x=1#main-content");
        href.ShouldNotContain("attacker", StringComparison.Ordinal);
    }

    [Fact]
    public void Link_is_never_scheme_relative_when_the_request_path_starts_with_two_slashes()
    {
        // Arrange
        Services.GetRequiredService<NavigationManager>().NavigateTo("http://localhost//evil.example/x?y=1");

        // Act
        var cut = Render<SkipLink>(parameters => parameters.AddChildContent("Skip"));

        // Assert
        cut.Find("a").GetAttribute("href").ShouldBe("/evil.example/x?y=1#main-content");
    }

    [Fact]
    public void Blank_target_ID_is_rejected()
    {
        // Act
        var render = () => Render<SkipLink>(parameters => parameters
            .Add(component => component.TargetId, " ")
            .AddChildContent("Skip"));

        // Assert
        render.ShouldThrow<ArgumentException>();
    }
}
