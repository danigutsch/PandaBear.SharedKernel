using Microsoft.AspNetCore.Components;

namespace SharedKernel.Blazor.Tests;

/// <summary>Tests the searchable option picker.</summary>
[Testing.TestScope(Testing.TestScope.Unit)]
public sealed class OptionPickerTests : BunitContext
{
    private readonly RecordingFailureReporter _failures = new();

    /// <summary>Reports failures to a recorder and lets focus calls succeed.</summary>
    public OptionPickerTests()
    {
        Services.AddSingleton<IUiFailureReporter>(_failures);
        JSInterop.Mode = JSRuntimeMode.Loose;
    }

    [Fact]
    public void The_first_search_runs_after_the_first_render_and_lists_the_options()
    {
        // Arrange & Act
        var cut = this.RenderPicker();

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("#customer option").Count.ShouldBe(4));
        cut.FindAll("#customer option").Select(option => option.TextContent)
            .ShouldBe(["-- Select Customer --", "Alice Adams", "Bob Brown", "Alicia Keys"]);
        cut.Find("label[for=customer]").TextContent.ShouldBe("Customer");
        cut.Find("label[for=customer-search]").TextContent.ShouldBe("Search customers");
        cut.Find("input[type=search]").GetAttribute("aria-controls").ShouldBe("customer");
    }

    [Fact]
    public void A_required_picker_marks_the_select_and_hides_the_star_from_assistive_technology()
    {
        // Arrange & Act
        var cut = this.RenderPicker(configure: parameters => parameters.Add(component => component.Required, true));

        // Assert
        cut.Find("#customer").GetAttribute("aria-required").ShouldBe("true");
        cut.Find(".required-mark").GetAttribute("aria-hidden").ShouldBe("true");
    }

    [Fact]
    public void A_disabled_picker_starts_no_search_and_disables_both_controls()
    {
        // Arrange
        var searches = new List<string>();

        // Act
        var cut = this.RenderPicker(OptionPickerRendering.Counting(searches), configure: parameters => parameters.Add(component => component.Disabled, true));

        // Assert
        searches.ShouldBeEmpty();
        cut.Find("#customer").HasAttribute("disabled").ShouldBeTrue();
        cut.Find("#customer-search").HasAttribute("disabled").ShouldBeTrue();
    }

    [Fact]
    public async Task Typing_searches_after_the_debounce_and_shows_only_the_matches()
    {
        // Arrange
        var cut = this.RenderPicker();
        cut.WaitForAssertion(() => cut.FindAll("#customer option").Count.ShouldBe(4));

        // Act
        await cut.Find("#customer-search").InputAsync(new ChangeEventArgs { Value = "alic" });

        // Assert
        cut.WaitForAssertion(
            () => cut.FindAll("#customer option").Select(option => option.TextContent)
                .ShouldBe(["-- Select Customer --", "Alice Adams", "Alicia Keys"]),
            TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task Choosing_an_option_sets_the_value_and_tells_the_caller_which_option()
    {
        // Arrange
        int? value = null;
        PickerOption? chosen = null;
        var cut = this.RenderPicker(
            onValueChanged: key => value = key,
            configure: parameters => parameters.Add(component => component.ChoiceChanged, option => chosen = option));
        cut.WaitForAssertion(() => cut.FindAll("#customer option").Count.ShouldBe(4));

        // Act
        await cut.Find("#customer").ChangeAsync(new ChangeEventArgs { Value = "2" });

        // Assert
        value.ShouldBe(2);
        chosen.ShouldBe(new PickerOption(2, "Bob Brown"));
    }

    [Fact]
    public async Task A_search_box_event_without_a_value_searches_the_empty_query()
    {
        // Arrange
        var cut = this.RenderPicker();
        cut.WaitForAssertion(() => cut.FindAll("#customer option").Count.ShouldBe(4));

        // Act
        await cut.Find("#customer-search").InputAsync(new ChangeEventArgs { Value = null });

        // Assert
        cut.Find("#customer-search").GetAttribute("value").ShouldBe(string.Empty);
    }

    [Fact]
    public async Task Choosing_the_empty_option_clears_the_value()
    {
        // Arrange
        int? value = 2;
        PickerOption? chosen = new(2, "Bob Brown");
        var cut = this.RenderPicker(
            value: 2,
            onValueChanged: key => value = key,
            configure: parameters => parameters.Add(component => component.ChoiceChanged, option => chosen = option));
        cut.WaitForAssertion(() => cut.FindAll("#customer option").Count.ShouldBe(4));

        // Act
        await cut.Find("#customer").ChangeAsync(new ChangeEventArgs { Value = string.Empty });

        // Assert
        value.ShouldBeNull();
        chosen.ShouldBeNull();
    }

    [Fact]
    public void A_saved_choice_outside_the_results_stays_selectable_with_the_label_the_form_gave()
    {
        // Arrange & Act
        var cut = this.RenderPicker(value: 99, configure: parameters => parameters.Add(component => component.SelectedLabel, "Zed Zimmer"));

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("#customer option").Count.ShouldBe(5));
        var retained = cut.FindAll("#customer option").ShouldHaveSingleItem(option => option.GetAttribute("value") == "99");
        retained.TextContent.ShouldBe("Zed Zimmer");
    }

    [Fact]
    public void A_saved_choice_outside_the_results_is_found_by_its_key_when_no_label_was_given()
    {
        // Arrange & Act
        var cut = this.RenderPicker(value: 99, configure: parameters => parameters
            .Add(component => component.Find, (key, _) => Task.FromResult<PickerOption?>(new PickerOption(key, "Zed Zimmer"))));

        // Assert
        cut.WaitForAssertion(() => cut.Find("#customer option[value='99']").TextContent.ShouldBe("Zed Zimmer"));
    }

    [Fact]
    public void A_saved_choice_that_cannot_be_found_shows_the_fallback_label()
    {
        // Arrange & Act
        var cut = this.RenderPicker(value: 99);

        // Assert
        cut.WaitForAssertion(() => cut.Find("#customer option[value='99']").TextContent.ShouldBe("Selected option"));
    }

    [Fact]
    public void A_failed_load_is_reported_and_shows_the_alert_and_not_the_exception()
    {
        // Arrange
        var load = OptionPickerRendering.Failing(new InvalidOperationException(HostileText.StackTrace));

        // Act
        var cut = this.RenderPicker(load);

        // Assert
        cut.WaitForAssertion(() => cut.Find("[role=alert]").TextContent.ShouldBe("The options could not be loaded."));
        cut.Markup.ShouldNotContain("secret", StringComparison.Ordinal);
        var report = _failures.Reports.ShouldHaveSingleItem();
        report.Operation.ShouldBe("Test.LoadCustomers");
    }

    [Fact]
    public void A_load_that_explains_itself_shows_its_own_copy_and_is_not_reported()
    {
        // Arrange
        var load = OptionPickerRendering.Failing(new OptionLoadFailedException("Customers are offline."));

        // Act
        var cut = this.RenderPicker(load);

        // Assert
        cut.WaitForAssertion(() => cut.Find("[role=alert]").TextContent.ShouldBe("Customers are offline."));
        _failures.Reports.ShouldBeEmpty();
    }

    [Fact]
    public void An_unavailable_message_replaces_the_alert_of_a_failed_load()
    {
        // Arrange
        var load = OptionPickerRendering.Failing(new OptionLoadFailedException("Customers are offline."));

        // Act
        var cut = this.RenderPicker(load, configure: parameters => parameters.Add(component => component.UnavailableMessage, "Showing the saved customer."));

        // Assert
        cut.WaitForAssertion(() => cut.Find(".option-picker__unavailable").TextContent.ShouldBe("Showing the saved customer."));
        cut.FindAll("[role=alert]").ShouldBeEmpty();
    }

    [Fact]
    public void Results_that_do_not_fit_the_limit_hint_to_narrow_the_search_in_the_given_language()
    {
        // Arrange & Act
        var cut = this.RenderPicker(
            configure: parameters => parameters
                .Add(component => component.Limit, 2)
                .Add(component => component.Texts, new OptionPickerTexts { Truncated = "Digite mais.", ShownFormat = "{0} de {1}" }));

        // Assert
        cut.WaitForAssertion(() => cut.Find("p.form-text").TextContent.ShouldBe("Digite mais."));
        cut.Find("[role=status]").TextContent.ShouldBe("2 de 3");
    }

    [Fact]
    public void An_option_name_is_text_and_not_markup()
    {
        // Arrange
        var load = OptionPickerRendering.Finding(new PickerOption(1, HostileText.Markup));

        // Act
        var cut = this.RenderPicker(load);

        // Assert
        cut.WaitForAssertion(() => cut.FindAll("#customer option").Count.ShouldBe(2));
        cut.FindAll("script, img").ShouldBeEmpty();
    }

    [Fact]
    public void A_picker_needs_its_load_and_its_ID_and_operation_name()
    {
        // Arrange & Act
        var model = new PickerFormModel();
        var render = () => Render<OptionPicker<int, PickerOption>>(parameters => parameters
            .Add(component => component.ValueExpression, () => model.Choice)
            .Add(component => component.KeyOf, static option => option.Id)
            .Add(component => component.LabelOf, static option => option.Name));

        // Assert
        render.ShouldThrow<ArgumentNullException>();
    }
}
