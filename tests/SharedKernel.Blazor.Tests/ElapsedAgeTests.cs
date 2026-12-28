namespace SharedKernel.Blazor.Tests;

/// <summary>Tests the age of something as of the moment that the server observed it.</summary>
[Testing.TestScope(Testing.TestScope.Unit)]
public sealed class ElapsedAgeTests : BunitContext
{
    private static readonly DateTimeOffset Observed = new(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void An_age_under_a_day_shows_hours_and_minutes_in_a_time_element()
    {
        // Act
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
        // Act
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
        // Act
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
        // Act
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
        // Act
        var cut = Render<ElapsedAge>(parameters => parameters
            .Add(component => component.Timestamp, Observed.AddMinutes(-90))
            .Add(component => component.ObservedAt, Observed)
            .Add(component => component.Texts, new ElapsedAgeTexts { HoursFormat = "{0} h e {1} min" }));

        // Assert
        cut.Find("time").TextContent.ShouldBe("1 h e 30 min");
    }

    [Theory]
    [InlineData(0, "just now")]
    [InlineData(59, "just now")]
    [InlineData(60, "1 minute ago")]
    [InlineData(300, "5 minutes ago")]
    [InlineData(3599, "59 minutes ago")]
    [InlineData(3600, "1 hour ago")]
    [InlineData(14340, "3 hours ago")]
    [InlineData(86400, "1 day ago")]
    [InlineData(349200, "4 days ago")]
    public void A_relative_age_names_only_its_largest_unit(int seconds, string expected)
    {
        // Act
        var cut = Render<ElapsedAge>(parameters => parameters
            .Add(component => component.Timestamp, Observed.AddSeconds(-seconds))
            .Add(component => component.ObservedAt, Observed)
            .Add(component => component.Relative, true));

        // Assert
        var time = cut.Find("time");
        time.TextContent.ShouldBe(expected);
        time.GetAttribute("datetime").ShouldBe(Observed.AddSeconds(-seconds).ToString("O", System.Globalization.CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData(30, "agora mesmo")]
    [InlineData(60, "há 1 minuto")]
    [InlineData(120, "há 2 minutos")]
    [InlineData(3600, "há 1 hora")]
    [InlineData(7200, "há 2 horas")]
    [InlineData(86400, "há 1 dia")]
    [InlineData(172800, "há 2 dias")]
    public void The_relative_texts_can_be_localized(int seconds, string expected)
    {
        // Arrange
        var texts = new ElapsedAgeTexts
        {
            JustNow = "agora mesmo",
            MinuteAgo = "há 1 minuto",
            MinutesAgoFormat = "há {0} minutos",
            HourAgo = "há 1 hora",
            HoursAgoFormat = "há {0} horas",
            DayAgo = "há 1 dia",
            DaysAgoFormat = "há {0} dias",
        };

        // Act
        var cut = Render<ElapsedAge>(parameters => parameters
            .Add(component => component.Timestamp, Observed.AddSeconds(-seconds))
            .Add(component => component.ObservedAt, Observed)
            .Add(component => component.Relative, true)
            .Add(component => component.Texts, texts));

        // Assert
        cut.Find("time").TextContent.ShouldBe(expected);
    }

    [Fact]
    public void A_relative_age_that_cannot_be_told_shows_the_missing_text()
    {
        // Act
        var cut = Render<ElapsedAge>(parameters => parameters
            .Add(component => component.Timestamp, Observed.AddMinutes(1))
            .Add(component => component.ObservedAt, Observed)
            .Add(component => component.Relative, true));

        // Assert
        cut.Markup.ShouldBe("Unavailable");
    }
}
