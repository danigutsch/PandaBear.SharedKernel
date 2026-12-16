namespace SharedKernel.DispositionHold.Abstractions.Tests.Unit;

/// <summary>Tests the filters and the order of a hold search.</summary>
public sealed class HoldSearchTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Active_keeps_unreleased_holds_whose_review_is_not_overdue()
    {
        // Arrange
        var active = HoldTestData.Place(reviewDueAt: Now);
        var overdue = HoldTestData.Place(reviewDueAt: Now.AddTicks(-1));
        var released = HoldTestData.Released(HoldTestData.Place(reviewDueAt: Now.AddDays(30)), Now.AddDays(-1));
        var search = new HoldSearch(HoldReviewState.Active, null, null, Now);

        // Act
        var result = search.Apply(new[] { active, overdue, released }.AsQueryable()).ToList();

        // Assert
        result.ShouldBe([active], "a review date equal to the search instant is not overdue");
    }

    [Fact]
    public void OverdueReview_keeps_unreleased_holds_whose_review_date_passed()
    {
        // Arrange
        var active = HoldTestData.Place(reviewDueAt: Now);
        var overdue = HoldTestData.Place(reviewDueAt: Now.AddTicks(-1));
        var released = HoldTestData.Released(HoldTestData.Place(reviewDueAt: Now.AddDays(-30)), Now.AddDays(-1));
        var search = new HoldSearch(HoldReviewState.OverdueReview, null, null, Now);

        // Act
        var result = search.Apply(new[] { active, overdue, released }.AsQueryable()).ToList();

        // Assert
        result.ShouldBe([overdue]);
    }

    [Fact]
    public void Released_keeps_only_released_holds()
    {
        // Arrange
        var open = HoldTestData.Place();
        var released = HoldTestData.Released(HoldTestData.Place(), Now.AddDays(-1));
        var search = new HoldSearch(HoldReviewState.Released, null, null, Now);

        // Act
        var result = search.Apply(new[] { open, released }.AsQueryable()).ToList();

        // Assert
        result.ShouldBe([released]);
    }

    [Fact]
    public void Without_filters_every_hold_is_kept()
    {
        // Arrange
        var open = HoldTestData.Place();
        var released = HoldTestData.Released(HoldTestData.Place(), Now.AddDays(-1));
        var search = new HoldSearch(null, null, null, Now);

        // Act
        var result = search.Apply(new[] { open, released }.AsQueryable()).ToList();

        // Assert
        result.Count.ShouldBe(2);
    }

    [Fact]
    public void Basis_keeps_only_holds_with_that_basis()
    {
        // Arrange
        var claim = HoldTestData.Place(basis: HoldBasis.LegalClaim);
        var inquiry = HoldTestData.Place(basis: HoldBasis.RegulatoryInquiry);
        var search = new HoldSearch(null, HoldBasis.RegulatoryInquiry, null, Now);

        // Act
        var result = search.Apply(new[] { claim, inquiry }.AsQueryable()).ToList();

        // Assert
        result.ShouldBe([inquiry]);
    }

    [Fact]
    public void ReleasedSince_keeps_holds_released_at_or_after_the_instant()
    {
        // Arrange
        var early = HoldTestData.Released(HoldTestData.Place(), Now.AddDays(-10));
        var boundary = HoldTestData.Released(HoldTestData.Place(), Now.AddDays(-5));
        var open = HoldTestData.Place();
        var search = new HoldSearch(null, null, Now.AddDays(-5), Now);

        // Act
        var result = search.Apply(new[] { early, boundary, open }.AsQueryable()).ToList();

        // Assert
        result.ShouldBe([boundary]);
    }

    [Fact]
    public void Scope_keeps_only_holds_of_that_scope()
    {
        // Arrange
        var first = HoldTestData.Place(scope: DispositionScope.From("document", "doc-1"));
        var second = HoldTestData.Place(scope: DispositionScope.From("document", "doc-2"));
        var search = new HoldSearch(null, null, null, Now) { Scope = DispositionScope.From("document", "doc-2") };

        // Act
        var result = search.Apply(new[] { first, second }.AsQueryable()).ToList();

        // Assert
        result.ShouldBe([second]);
    }

    [Fact]
    public void RestrainingOnly_keeps_holds_that_restrain_at_the_search_instant()
    {
        // Arrange
        var restraining = HoldTestData.Place();
        var expired = HoldTestData.Place(expiresAt: new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero));
        var released = HoldTestData.Released(HoldTestData.Place(), Now.AddDays(-1));
        var search = new HoldSearch(null, null, null, Now) { RestrainingOnly = true };

        // Act
        var result = search.Apply(new[] { restraining, expired, released }.AsQueryable()).ToList();

        // Assert
        result.ShouldBe([restraining]);
    }

    [Fact]
    public void Holds_are_ordered_by_placement_and_then_by_identifier()
    {
        // Arrange
        var low = HoldTestData.Place(id: new Guid("00000000-0000-0000-0000-000000000001"));
        var high = HoldTestData.Place(id: new Guid("00000000-0000-0000-0000-000000000002"));
        var search = new HoldSearch(null, null, null, Now);

        // Act
        var result = search.Apply(new[] { high, low }.AsQueryable()).ToList();

        // Assert
        result.ShouldBe([low, high], "holds placed at the same instant are ordered by identifier");
    }

    [Fact]
    public void Apply_rejects_a_missing_query()
    {
        // Arrange
        var search = new HoldSearch(null, null, null, Now);
        Func<object> apply = () => search.Apply(null!);

        // Act
        var exception = apply.ShouldThrow<ArgumentNullException>();

        // Assert
        exception.ParamName.ShouldBe("holds");
    }
}
