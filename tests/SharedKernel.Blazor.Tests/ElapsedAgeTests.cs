namespace SharedKernel.Blazor.Tests;

/// <summary>Tests the age of something as of the moment that the server observed it.</summary>
[Testing.TestScope(Testing.TestScope.Unit)]
public sealed class ElapsedAgeTests : BunitContext
{
    private static readonly DateTimeOffset Observed = new(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void An_age_under_a_day_shows_hours_and_minutes_in_a_time_element()
    {
        // Arrange & Act
        var cut = Render<ElapsedAge>(parameters => parameters
            .Add(component => component.Timestamp, Observed.AddMinutes(-135))
            .Add(component => component.ObservedAt, Observed)
            .AddUnmatched("class", "age"));

        // Assert
        var time = cut.Find("time");
        time.TextContent.ShouldBe("2h 15m");
        time.GetAttribute("datetime").ShouldBe("2026-12-15T09:45:00.0000000+00:00");
        time.GetAttribute("class").ShouldBe("age");
    }

    [Fact]
    public void An_age_of_days_shows_days_hours_and_minutes()
    {
        // Arrange & Act
        var cut = Render<ElapsedAge>(parameters => parameters
            .Add(component => component.Timestamp, Observed.AddDays(-3).AddHours(-4).AddMinutes(-5))
            .Add(component => component.ObservedAt, Observed));

        // Assert
        cut.Find("time").TextContent.ShouldBe("3d 4h 5m");
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public void A_missing_time_shows_the_missing_text(bool hasTimestamp, bool hasObservation)
    {
        // Arrange & Act
        var cut = Render<ElapsedAge>(parameters => parameters
            .Add(component => component.Timestamp, hasTimestamp ? Observed : null)
            .Add(component => component.ObservedAt, hasObservation ? Observed : null));

        // Assert
        cut.Markup.ShouldBe("Unavailable");
        cut.FindAll("time").ShouldBeEmpty();
    }

    [Fact]
    public void A_timestamp_after_the_observation_is_not_a_negative_age()
    {
        // Arrange & Act
        var cut = Render<ElapsedAge>(parameters => parameters
            .Add(component => component.Timestamp, Observed.AddMinutes(1))
            .Add(component => component.ObservedAt, Observed)
            .Add(component => component.Texts, new ElapsedAgeTexts { Missing = "Indisponível" }));

        // Assert
        cut.Markup.ShouldBe("Indisponível");
    }

    [Fact]
    public void The_formats_can_be_localized()
    {
        // Arrange & Act
        var cut = Render<ElapsedAge>(parameters => parameters
            .Add(component => component.Timestamp, Observed.AddMinutes(-90))
            .Add(component => component.ObservedAt, Observed)
            .Add(component => component.Texts, new ElapsedAgeTexts { HoursFormat = "{0} h e {1} min" }));

        // Assert
        cut.Find("time").TextContent.ShouldBe("1 h e 30 min");
    }
}
