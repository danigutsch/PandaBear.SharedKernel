using Microsoft.AspNetCore.Components.Forms;
using static SharedKernel.Blazor.Tests.ServerValidationFixtures;

namespace SharedKernel.Blazor.Tests;

/// <summary>Tests applying server validation errors to an <see cref="EditContext" />.</summary>
[Testing.TestScope(Testing.TestScope.Unit)]
public sealed class ServerValidationBinderTests
{
    [Fact]
    public void Known_fields_are_stored_per_field_and_matched_without_regard_to_case()
    {
        // Arrange
        using var form = BoundForm.Bound();

        // Act
        var result = form.Binder.Apply(Errors(("name", ["Name is required."])));

        // Assert
        form.NameMessages.ShouldBeEquivalentTo("Name is required.");
        result.HasUnplacedErrors.ShouldBeFalse();
        result.Issues.ShouldHaveSingleItem().FieldName.ShouldBe("Name");
    }

    [Fact]
    public void Unknown_and_model_level_keys_are_unplaced_and_never_stored()
    {
        // Arrange
        using var form = BoundForm.Bound();

        // Act
        var result = form.Binder.Apply(Errors(("", ["Model level."]), ("Nope", ["Unknown."])));

        // Assert
        result.HasUnplacedErrors.ShouldBeTrue();
        result.Issues.ShouldBeEmpty();
        form.AllMessages.ShouldBeEmpty();
    }

    [Fact]
    public void Overlong_field_names_are_unplaced()
    {
        // Arrange
        using var form = BoundForm.Bound();

        // Act
        var result = form.Binder.Apply(Errors((HostileText.VeryLong(10_000), ["Bad."])));

        // Assert
        result.HasUnplacedErrors.ShouldBeTrue();
        form.AllMessages.ShouldBeEmpty();
    }

    [Fact]
    public void Overlong_messages_are_truncated_to_the_bound()
    {
        // Arrange
        using var form = BoundForm.Bound(options => options with { MaxMessageLength = 40 });

        // Act
        form.Binder.Apply(Errors(("Name", [HostileText.VeryLong(10_000)])));

        // Assert
        var stored = form.NameMessages.ShouldHaveSingleItem();
        stored.Length.ShouldBeLessThanOrEqualTo(40);
    }

    [Theory]
    [InlineData(HostileText.StackTrace)]
    [InlineData(HostileText.MultilineStackTrace)]
    public void Stack_trace_like_messages_are_replaced_by_the_fallback_message(string hostile)
    {
        // Arrange
        using var form = BoundForm.Bound();

        // Act
        var result = form.Binder.Apply(Errors(("Name", [hostile])));

        // Assert
        var stored = form.NameMessages.ShouldHaveSingleItem();
        stored.ShouldBe("This value is not valid.");
        result.Issues.ShouldHaveSingleItem().Message.ShouldBe("This value is not valid.");
    }

    [Fact]
    public void Message_and_field_counts_are_bounded()
    {
        // Arrange
        using var form = BoundForm.Bound(options => options with { MaxMessagesPerField = 2 });

        // Act
        var result = form.Binder.Apply(Errors(("Name", ["a", "b", "c", "d"])));

        // Assert
        form.NameMessages.Count().ShouldBe(2);
        result.Issues.ShouldHaveCount(2);
    }

    [Fact]
    public void Changing_a_field_clears_only_that_fields_server_messages()
    {
        // Arrange
        using var form = BoundForm.Bound();
        form.Binder.Apply(Errors(("Name", ["Name taken."]), ("Email", ["Email taken."])));

        // Act
        form.Context.NotifyFieldChanged(form.Context.Field(nameof(ServerValidationModel.Name)));

        // Assert
        form.NameMessages.ShouldBeEmpty();
        form.EmailMessages.ShouldBeEquivalentTo("Email taken.");
    }

    [Fact]
    public void Apply_replaces_earlier_messages_and_clear_removes_them()
    {
        // Arrange
        using var form = BoundForm.Bound();
        form.Binder.Apply(Errors(("Name", ["First."])));

        // Act
        form.Binder.Apply(Errors(("Email", ["Second."])));

        // Assert
        form.NameMessages.ShouldBeEmpty();
        form.EmailMessages.ShouldBeEquivalentTo("Second.");

        // Act
        form.Binder.Clear();

        // Assert
        form.AllMessages.ShouldBeEmpty();
    }

    [Fact]
    public void Disposed_binder_no_longer_reacts_to_field_changes()
    {
        // Arrange
        using var form = BoundForm.Bound();
        form.Binder.Apply(Errors(("Name", ["Name taken."])));
        form.Binder.Dispose();

        // Act
        form.Context.NotifyFieldChanged(form.Context.Field(nameof(ServerValidationModel.Name)));

        // Assert
        form.NameMessages.ShouldBeEquivalentTo("Name taken.");
    }

    [Fact]
    public void Validation_outcome_errors_are_applied_and_missing_errors_are_empty()
    {
        // Arrange
        using var form = BoundForm.Bound();
        var outcome = new HttpOutcome
        {
            Kind = HttpOutcomeKind.ValidationProblem,
            ValidationErrors = Errors(("Name", ["Name is required."])),
        };

        // Act
        var withErrors = form.Binder.Apply(outcome);
        var withoutErrors = form.Binder.Apply(new HttpOutcome { Kind = HttpOutcomeKind.ValidationProblem });

        // Assert
        withErrors.Issues.ShouldHaveSingleItem();
        withoutErrors.Issues.ShouldBeEmpty();
        withoutErrors.HasUnplacedErrors.ShouldBeFalse();
        form.AllMessages.ShouldBeEmpty();
    }

    [Fact]
    public void Summary_items_link_each_issue_to_the_field_ID_chosen_by_the_caller()
    {
        // Arrange
        using var form = BoundForm.Bound();
        var result = form.Binder.Apply(Errors(("Email", ["Email taken."])));

        // Act
        var items = result.ToSummaryItems(fieldName => "input-" + fieldName);

        // Assert
        var item = items.ShouldHaveSingleItem();
        item.TargetId.ShouldBe("input-Email");
        item.Message.ShouldBe("Email taken.");
    }

    [Fact]
    public void Identical_messages_for_one_field_are_shown_once()
    {
        // Arrange
        using var form = BoundForm.Bound();

        // Act
        var result = form.Binder.Apply(Errors(("Name", ["Taken.", "Taken.", "Taken."])));

        // Assert
        form.NameMessages.ShouldHaveSingleItem();
        result.Issues.ShouldHaveSingleItem();
    }

    [Fact]
    public void Message_cap_applies_across_case_variant_keys_and_reports_dropped_messages()
    {
        // Arrange
        using var form = BoundForm.Bound(options => options with { MaxMessagesPerField = 2 });

        // Act
        var result = form.Binder.Apply(Errors(("name", ["a", "b"]), ("NAME", ["c", "d"])));

        // Assert
        form.NameMessages.Count().ShouldBe(2);
        result.HasUnplacedErrors.ShouldBeTrue();
    }

    [Fact]
    public void Messages_dropped_by_the_per_field_cap_set_the_unplaced_flag()
    {
        // Arrange
        using var form = BoundForm.Bound(options => options with { MaxMessagesPerField = 2 });

        // Act
        var result = form.Binder.Apply(Errors(("Name", ["a", "b", "c"])));

        // Assert
        result.HasUnplacedErrors.ShouldBeTrue();
    }

    [Fact]
    public void Keys_beyond_the_field_cap_are_unplaced_even_when_known()
    {
        // Arrange
        using var form = BoundForm.Bound(options => options with { MaxFields = 1 });

        // Act
        var result = form.Binder.Apply(Errors(("Name", ["a"]), ("Email", ["b"])));

        // Assert
        result.HasUnplacedErrors.ShouldBeTrue();
        result.Issues.ShouldHaveSingleItem().FieldName.ShouldBe("Name");
        form.EmailMessages.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_new_validation_request_clears_server_messages_so_unchanged_data_can_be_resubmitted()
    {
        // Arrange
        using var form = BoundForm.Bound();
        form.Binder.Apply(Errors(("Name", ["Name taken."])));

        // Act
        var valid = await form.Context.ValidateAsync(Xunit.TestContext.Current.CancellationToken);

        // Assert
        valid.ShouldBeTrue();
        form.AllMessages.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Non_positive_bounds_are_rejected(int bound)
    {
        // Arrange
        var options = Options();

        // Act
        var length = () => options with { MaxMessageLength = bound };
        var name = () => options with { MaxFieldNameLength = bound };
        var perField = () => options with { MaxMessagesPerField = bound };
        var fields = () => options with { MaxFields = bound };

        // Assert
        length.ShouldThrow<ArgumentOutOfRangeException>();
        name.ShouldThrow<ArgumentOutOfRangeException>();
        perField.ShouldThrow<ArgumentOutOfRangeException>();
        fields.ShouldThrow<ArgumentOutOfRangeException>();
    }
}
