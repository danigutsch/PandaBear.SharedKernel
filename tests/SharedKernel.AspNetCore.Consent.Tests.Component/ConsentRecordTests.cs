using System.Net;
using Microsoft.Extensions.Options;
using SharedKernel.Privacy;

namespace SharedKernel.AspNetCore.Consent.Tests.Component;

/// <summary>Tests the optional record of each decision: what is written, what the cookie carries, and that a broken store never fails the visitor.</summary>
public sealed class ConsentRecordTests
{
    private const string ValidId = "AAAAAAAAAAAAAAAAAAAAAA";

    [Fact]
    public async Task Accepting_writes_exactly_one_record_with_the_time_the_catalog_version_the_categories_the_action_and_the_notice_version()
    {
        // Arrange
        await using var app = await RecordedSite.Start<InMemoryConsentRecordStore>();
        using var visitor = app.Visit();

        // Act
        using var response = await visitor.Decide("accept");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.SeeOther);
        var record = RecordedSite.Records(app).ShouldHaveSingleItem();
        record.Id.Length.ShouldBe(22);
        record.At.ShouldBe(FixedClock.Now);
        record.CatalogVersion.ShouldBe(RecordedSite.Version(app));
        record.Granted.ShouldBe([ConsentCategory.Functional, ConsentCategory.Analytics]);
        record.Action.ShouldBe(ConsentAction.AcceptAll);
        record.NoticeVersion.ShouldBe(RecordedSite.NoticeVersion);
    }

    [Fact]
    public async Task Rejecting_and_saving_a_selection_each_write_a_record_of_what_was_done()
    {
        // Arrange
        await using var app = await RecordedSite.Start<InMemoryConsentRecordStore>();
        using var visitor = app.Visit();

        // Act
        using var rejected = await visitor.Decide("reject");
        using var saved = await visitor.Decide("save", "/page", ConsentCategory.Analytics, ConsentCategory.Marketing);

        // Assert
        var records = RecordedSite.Records(app);
        records.Count.ShouldBe(2);
        records[0].Action.ShouldBe(ConsentAction.RejectAll);
        records[0].Granted.ShouldBeEmpty("a rejection grants nothing");
        records[1].Action.ShouldBe(ConsentAction.Selection);
        records[1].Granted.ShouldBe([ConsentCategory.Analytics]);
        records[1].Id.ShouldNotBe(records[0].Id);
    }

    [Fact]
    public async Task The_cookie_carries_the_record_ID_as_a_fourth_part_and_the_consent_state_returns_it()
    {
        // Arrange
        await using var app = await RecordedSite.Start<InMemoryConsentRecordStore>();
        using var visitor = app.Visit();

        // Act
        using var response = await visitor.Decide("accept");
        var shown = await visitor.GetText("/record");
        var state = await visitor.GetText("/state");

        // Assert
        var record = RecordedSite.Records(app).ShouldHaveSingleItem();
        var parts = visitor.Cookies["consent"].Split('.');
        parts.Length.ShouldBe(4);
        parts[0].ShouldBe(RecordedSite.Version(app));
        parts[2].ShouldBe(FixedClock.Now.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture));
        parts[3].ShouldBe(record.Id);
        shown.ShouldBe(record.Id);
        state.ShouldBe("needed=False;signal=False;granted=StrictlyNecessary,Functional,Analytics;decided=True");
    }

    [Fact]
    public async Task Without_a_store_nothing_is_recorded_and_the_cookie_keeps_three_parts()
    {
        // Arrange
        await using var app = await ConsentTestApp.Start(declarations: TestFeatures.ThemeAndStats, configure: static options => options.NoticeVersion = "1");
        using var visitor = app.Visit();

        // Act
        using var response = await visitor.Decide("accept");
        var shown = await visitor.GetText("/record");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.SeeOther);
        app.Services.GetService<IConsentRecordStore>().ShouldBeNull();
        visitor.Cookies["consent"].Split('.').Length.ShouldBe(3);
        shown.ShouldBe("none");
        app.Meters.Sum(ConsentTelemetry.RecordFailuresCounterName).ShouldBe(0);
    }

    [Fact]
    public async Task A_store_that_throws_on_an_accept_stores_no_consent_still_redirects_and_is_counted_and_logged_by_exception_type_only()
    {
        // Arrange
        await using var app = await RecordedSite.Start<FailingConsentRecordStore>();
        using var visitor = app.Visit();

        // Act
        using var response = await visitor.Decide("accept");
        var state = await visitor.GetText("/state");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.SeeOther);
        response.Headers.Location.ShouldBe(new Uri("/page", UriKind.Relative));
        visitor.Cookies.ContainsKey("consent").ShouldBeFalse("consent is never honoured without its record");
        state.ShouldBe("needed=True;signal=False;granted=StrictlyNecessary;decided=False");
        app.Meters.Sum(ConsentTelemetry.RecordFailuresCounterName).ShouldBe(1);
        var entry = app.Logs.Records.ShouldHaveSingleItem();
        entry.EventId.Id.ShouldBe(ConsentTelemetry.RecordNotStoredEventId);
        entry.Message.ShouldContain(nameof(InvalidOperationException), StringComparison.Ordinal);
        entry.Message.ShouldNotContain(FailingConsentRecordStore.Message, StringComparison.Ordinal);
        entry.Exception.ShouldBeNull();
    }

    [Fact]
    public async Task A_store_that_never_answers_an_accept_delays_the_visitor_only_for_the_record_timeout_and_stores_no_consent()
    {
        // Arrange
        await using var app = await RecordedSite.Start<StalledConsentRecordStore>(static options => options.RecordTimeout = TimeSpan.FromMilliseconds(50));
        using var visitor = app.Visit();

        // Act
        using var response = await visitor.Decide("accept");
        var state = await visitor.GetText("/state");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.SeeOther);
        visitor.Cookies.ContainsKey("consent").ShouldBeFalse("the record was not stored in time");
        state.ShouldBe("needed=True;signal=False;granted=StrictlyNecessary;decided=False");
        app.Meters.Sum(ConsentTelemetry.RecordFailuresCounterName).ShouldBe(1);
        app.Logs.Records.ShouldHaveSingleItem().Message.ShouldContain(nameof(TimeoutException), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_selection_that_grants_a_category_is_not_stored_when_the_store_throws_and_expires_no_other_cookie()
    {
        // Arrange
        await using var app = await RecordedSite.Start<FailingConsentRecordStore>();
        using var visitor = app.Visit();
        visitor.Hold(TestFeatures.ThemeCookie, "dark");

        // Act
        using var response = await visitor.Decide("save", "/page", ConsentCategory.Analytics);

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.SeeOther);
        visitor.Cookies.ContainsKey("consent").ShouldBeFalse("the selection grants a category and has no record");
        visitor.Cookies[TestFeatures.ThemeCookie].ShouldBe("dark", "nothing was decided, so nothing is expired");
    }

    [Fact]
    public async Task An_earlier_decision_does_not_stay_in_force_when_a_new_grant_cannot_be_recorded()
    {
        // Arrange
        await using var app = await RecordedSite.Start<FailingConsentRecordStore>();
        using var visitor = app.Visit();
        visitor.Hold("consent", $"{RecordedSite.Version(app)}.6.1700000000");

        // Act
        using var response = await visitor.Decide("save", "/page", ConsentCategory.Analytics);
        var state = await visitor.GetText("/state");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.SeeOther);
        state.ShouldBe("needed=True;signal=False;granted=StrictlyNecessary;decided=False");
    }

    [Theory]
    [InlineData("reject")]
    [InlineData("save")]
    public async Task A_decision_that_grants_nothing_is_stored_in_a_three_part_cookie_when_the_store_throws(string action)
    {
        // Arrange
        await using var app = await RecordedSite.Start<FailingConsentRecordStore>();
        using var visitor = app.Visit();

        // Act
        using var response = await visitor.Decide(action);
        var state = await visitor.GetText("/state");

        // Assert
        response.StatusCode.ShouldBe(HttpStatusCode.SeeOther);
        visitor.Cookies["consent"].Split('.').Length.ShouldBe(3, "a refusal needs no proof and must not be asked again");
        state.ShouldBe("needed=False;signal=False;granted=StrictlyNecessary;decided=True");
        app.Meters.Sum(ConsentTelemetry.RecordFailuresCounterName).ShouldBe(1);
    }

    [Fact]
    public async Task A_cookie_without_a_record_ID_still_reads_when_a_store_is_registered()
    {
        // Arrange
        await using var app = await RecordedSite.Start<InMemoryConsentRecordStore>();
        using var visitor = app.Visit();
        visitor.Hold("consent", $"{RecordedSite.Version(app)}.4.1700000000");

        // Act
        var state = await visitor.GetText("/state");
        var shown = await visitor.GetText("/record");

        // Assert
        state.ShouldBe("needed=False;signal=False;granted=StrictlyNecessary,Analytics;decided=True");
        shown.ShouldBe("none");
        RecordedSite.Records(app).ShouldBeEmpty("reading a decision records nothing");
    }

    [Fact]
    public async Task A_cookie_with_a_well_formed_record_ID_reads_without_a_store()
    {
        // Arrange
        await using var app = await ConsentTestApp.Start(declarations: TestFeatures.ThemeAndStats);
        using var visitor = app.Visit();
        visitor.Hold("consent", $"{RecordedSite.Version(app)}.4.1700000000.{ValidId}");

        // Act
        var state = await visitor.GetText("/state");
        var shown = await visitor.GetText("/record");

        // Assert
        state.ShouldBe("needed=False;signal=False;granted=StrictlyNecessary,Analytics;decided=True");
        shown.ShouldBe(ValidId);
    }

    [Theory]
    [InlineData("")]
    [InlineData("short")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAAA")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAA=")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAA+")]
    [InlineData("AAAAAAAAAAAAAAAAAAAA<>")]
    [InlineData("AAAAAAAAAAAAAAAAAAAAAA.AAAAAAAAAAAAAAAAAAAAAA")]
    public async Task A_cookie_whose_record_ID_is_malformed_counts_as_no_decision_without_failing_or_logging(string id)
    {
        // Arrange
        await using var app = await RecordedSite.Start<InMemoryConsentRecordStore>();
        using var visitor = app.Visit();
        visitor.Hold("consent", $"{RecordedSite.Version(app)}.4.1700000000.{id}");

        // Act
        var state = await visitor.GetText("/state");
        var shown = await visitor.GetText("/record");

        // Assert
        state.ShouldBe("needed=True;signal=False;granted=StrictlyNecessary;decided=False");
        shown.ShouldBe("none");
        app.Logs.Records.ShouldBeEmpty();
    }

    [Fact]
    public async Task No_log_entry_or_measurement_carries_a_record_ID()
    {
        // Arrange
        await using var app = await RecordedSite.Start<InMemoryConsentRecordStore>();
        using var visitor = app.Visit();

        // Act
        using var response = await visitor.Decide("accept");
        var state = await visitor.GetText("/state");

        // Assert
        var id = RecordedSite.Records(app).ShouldHaveSingleItem().Id;
        state.ShouldContain("decided=True", StringComparison.Ordinal);
        app.Logs.Records.ShouldAllSatisfy(entry => entry.Message.ShouldNotContain(id, StringComparison.Ordinal));
        app.Meters.Measurements.ShouldAllSatisfy(measurement => measurement.Tags.Values.ShouldAllSatisfy(value => $"{value}".ShouldNotContain(id, StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("v 1")]
    [InlineData("v/1")]
    [InlineData("versão")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public async Task A_notice_version_that_is_not_a_short_plain_label_stops_the_host_without_repeating_it(string version)
    {
        // Act
        var start = async () => await ConsentTestApp.StartFailing(null, options => options.NoticeVersion = version);

        // Assert
        var exception = await start.ShouldThrow<OptionsValidationException>();
        exception.Message.ShouldContain(nameof(ConsentOptions.NoticeVersion), StringComparison.Ordinal);
        exception.Message.ShouldNotContain("versão", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("1")]
    [InlineData("2.1_pt-BR")]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public async Task A_notice_version_of_up_to_sixty_four_letters_digits_dots_underscores_and_hyphens_is_accepted(string version)
    {
        // Arrange
        await using var app = await ConsentTestApp.Start(configure: options => options.NoticeVersion = version);

        // Act
        var options = app.Services.GetRequiredService<IOptions<ConsentOptions>>().Value;

        // Assert
        options.NoticeVersion.ShouldBe(version);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(30_001)]
    public async Task A_record_timeout_outside_zero_to_thirty_seconds_stops_the_host(int milliseconds)
    {
        // Act
        var start = async () => await ConsentTestApp.StartFailing(null, options => options.RecordTimeout = TimeSpan.FromMilliseconds(milliseconds));

        // Assert
        var exception = await start.ShouldThrow<OptionsValidationException>();
        exception.Message.ShouldContain(nameof(ConsentOptions.RecordTimeout), StringComparison.Ordinal);
    }

    [Fact]
    public void The_first_registered_store_stays_and_a_missing_service_collection_is_refused()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        services.AddConsentRecordStore<InMemoryConsentRecordStore>().AddConsentRecordStore<FailingConsentRecordStore>();
        var withoutServices = () => ConsentRecordStoreServiceCollectionExtensions.AddConsentRecordStore<InMemoryConsentRecordStore>(null!);

        // Assert
        var descriptor = services.ShouldHaveSingleItem(item => item.ServiceType == typeof(IConsentRecordStore));
        descriptor.ImplementationType.ShouldBe(typeof(InMemoryConsentRecordStore));
        descriptor.Lifetime.ShouldBe(ServiceLifetime.Singleton);
        withoutServices.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("services");
    }

    [Fact]
    public void A_record_keeps_its_values_in_UTC_with_the_categories_ascending_and_once()
    {
        // Arrange
        var local = new DateTimeOffset(2030, 5, 6, 10, 8, 9, TimeSpan.FromHours(3));

        // Act
        var record = new ConsentRecord(ValidId, local, "3f9a0c6d21b7e845", [ConsentCategory.Marketing, ConsentCategory.Analytics, ConsentCategory.Marketing], ConsentAction.Selection, null);

        // Assert
        record.Id.ShouldBe(ValidId);
        record.At.ShouldBe(local);
        record.At.Offset.ShouldBe(TimeSpan.Zero);
        record.CatalogVersion.ShouldBe("3f9a0c6d21b7e845");
        record.Granted.ShouldBe([ConsentCategory.Analytics, ConsentCategory.Marketing]);
        record.Action.ShouldBe(ConsentAction.Selection);
        record.NoticeVersion.ShouldBeNull();
    }

    [Fact]
    public void A_record_refuses_values_that_are_not_what_they_claim_to_be()
    {
        // Act
        var badId = () => new ConsentRecord("not-an-id", FixedClock.Now, "v", [], ConsentAction.AcceptAll, null);
        var noId = () => new ConsentRecord(null!, FixedClock.Now, "v", [], ConsentAction.AcceptAll, null);
        var blankVersion = () => new ConsentRecord(ValidId, FixedClock.Now, " ", [], ConsentAction.AcceptAll, null);
        var noCategories = () => new ConsentRecord(ValidId, FixedClock.Now, "v", null!, ConsentAction.AcceptAll, null);
        var badCategory = () => new ConsentRecord(ValidId, FixedClock.Now, "v", [(ConsentCategory)99], ConsentAction.AcceptAll, null);
        var badAction = () => new ConsentRecord(ValidId, FixedClock.Now, "v", [], (ConsentAction)99, null);
        var badNotice = () => new ConsentRecord(ValidId, FixedClock.Now, "v", [], ConsentAction.AcceptAll, "v 1");

        // Assert
        badId.ShouldThrow<ArgumentException>().ParamName.ShouldBe("id");
        noId.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("id");
        blankVersion.ShouldThrow<ArgumentException>().ParamName.ShouldBe("catalogVersion");
        noCategories.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("granted");
        badCategory.ShouldThrow<ArgumentOutOfRangeException>().ParamName.ShouldBe("granted");
        badAction.ShouldThrow<ArgumentOutOfRangeException>().ParamName.ShouldBe("action");
        badNotice.ShouldThrow<ArgumentException>().ParamName.ShouldBe("noticeVersion");
    }

    [Fact]
    public void A_new_record_ID_is_twenty_two_URL_safe_characters_and_differs_each_time()
    {
        // Act
        var ids = Enumerable.Range(0, 64).Select(static _ => ConsentRecord.NewId()).ToArray();

        // Assert
        ids.ShouldAllSatisfy(id => ConsentRecord.IsId(id).ShouldBeTrue());
        ids.ShouldAllSatisfy(id => Uri.EscapeDataString(id).ShouldBe(id));
        ids.Distinct(StringComparer.Ordinal).Count().ShouldBe(64);
    }
}
