using Microsoft.Playwright;

namespace SharedKernel.Blazor.Tests.Browser;

/// <summary>
/// Tests in Chromium that a server render never writes a value back into the control the user is entering it in. Such a write carries the
/// value of an earlier event, so on a slow connection it removes what was typed since. The tests record every write of <c>value</c> the
/// circuit makes, so they do not depend on timing. They skip when the browser is not installed.
/// </summary>
[Testing.TestScope(Testing.TestScope.System)]
public sealed class TypedValueBrowserTests(ChromiumFixture chromium) : IClassFixture<ChromiumFixture>
{
    private const string WrittenValues = "control => control.writes.join(',')";

    private const string RecordWrites = """
        control => {
            const native = Object.getOwnPropertyDescriptor(Object.getPrototypeOf(control), 'value');
            control.writes = [];
            Object.defineProperty(control, 'value', {
                configurable: true,
                get() { return native.get.call(this); },
                set(value) { this.writes.push(value); native.set.call(this, value); },
            });
        }
        """;

    [ChromiumFact]
    public async Task The_country_search_is_not_written_back_while_typing()
    {
        // Arrange
        await using var host = await PickerHost.Start();
        var page = await chromium.Browser.OpenPicker(host, chosen: 0);
        await page.Locator("#country").ClickAsync();
        var search = page.Locator(".country-selector__search");
        await search.EvaluateAsync(RecordWrites);

        // Act
        await search.PressSequentiallyAsync("brazil");
        await Assertions.Expect(page.Locator(".country-selector__item")).ToHaveCountAsync(1);

        // Assert
        var searchWrites = await search.EvaluateAsync<string>(WrittenValues);
        searchWrites.ShouldBe(string.Empty);
        await page.CloseAsync();
    }

    [ChromiumFact]
    public async Task The_option_search_and_choice_are_not_written_back()
    {
        // Arrange
        await using var host = await PickerHost.Start();
        var page = await chromium.Browser.OpenPicker(host, chosen: 0);
        var search = page.Locator("#customer-search");
        var choice = page.Locator("#customer");
        await Assertions.Expect(choice.Locator("option")).ToHaveCountAsync(4);
        await search.EvaluateAsync(RecordWrites);

        // Act
        await search.PressSequentiallyAsync("bob");
        await Assertions.Expect(choice.Locator("option")).ToHaveCountAsync(2);
        await choice.EvaluateAsync(RecordWrites);
        await choice.SelectOptionAsync("2");
        await Assertions.Expect(page.Locator("#chosen-customer")).ToHaveTextAsync("2");

        // Assert
        var searchWrites = await search.EvaluateAsync<string>(WrittenValues);
        searchWrites.ShouldBe(string.Empty);
        var choiceWrites = await choice.EvaluateAsync<string>(WrittenValues);
        choiceWrites.ShouldBe(string.Empty);
        await page.CloseAsync();
    }

    [ChromiumFact]
    public async Task The_image_search_is_not_written_back_while_typing()
    {
        // Arrange
        await using var host = await PickerHost.Start();
        var page = await chromium.Browser.OpenPicker(host, chosen: 0);
        await page.PickerButton("cover", "Find an image, Cover").ClickAsync();
        var search = page.Locator("#cover-search");
        await search.EvaluateAsync(RecordWrites);

        // Act
        await search.PressSequentiallyAsync("0500");
        await Assertions.Expect(page.Locator("#cover-status")).ToContainTextAsync("that match ‘0500’.");

        // Assert
        var searchWrites = await search.EvaluateAsync<string>(WrittenValues);
        searchWrites.ShouldBe(string.Empty);
        await page.CloseAsync();
    }
}
