namespace SharedKernel.Privacy.Tests.Unit;

/// <summary>Tests periods of an exact length and of calendar months or years, and what they do to the version of a catalog.</summary>
public sealed class RetentionPeriodTests
{
    [Theory]
    [InlineData("P13M", 13)]
    [InlineData("P2Y", 24)]
    [InlineData("P1Y6M", 18)]
    public void A_setting_in_months_or_years_is_read_as_calendar_months(string text, int months)
    {
        // Act
        var read = RetentionPeriod.TryParse(text, out var period);

        // Assert
        read.ShouldBeTrue();
        period.ShouldBe(RetentionPeriod.FromMonths(months));
        period.Duration.ShouldBe(TimeSpan.Zero);
    }

    [Fact]
    public void A_setting_in_the_form_of_a_time_span_keeps_its_exact_length()
    {
        // Act
        var read = RetentionPeriod.TryParse("396.00:00:00", out var period);

        // Assert
        read.ShouldBeTrue();
        period.ShouldBe(RetentionPeriod.FromTimeSpan(TimeSpan.FromDays(396)));
        period.Months.ShouldBe(0);
        period.ToString().ShouldBe("396.00:00:00");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("P")]
    [InlineData("P0M")]
    [InlineData("P30D")]
    [InlineData("P-1M")]
    [InlineData("P13M\n")]
    [InlineData("P999999999999M")]
    [InlineData("13 months")]
    public void A_setting_that_is_no_period_is_refused(string? text)
    {
        // Act
        var read = RetentionPeriod.TryParse(text, out var period);

        // Assert
        read.ShouldBeFalse();
        period.ShouldBe(default);
    }

    [Fact]
    public void Years_are_twelve_months_each_and_a_period_has_at_least_one()
    {
        // Act
        var years = RetentionPeriod.FromYears(2);
        Action noMonths = () => RetentionPeriod.FromMonths(0);
        Action noYears = () => RetentionPeriod.FromYears(0);

        // Assert
        years.ShouldBe(RetentionPeriod.FromMonths(24));
        years.ToString().ShouldBe("P24M");
        noMonths.ShouldThrow<ArgumentOutOfRangeException>().ParamName.ShouldBe("months");
        noYears.ShouldThrow<ArgumentOutOfRangeException>().ParamName.ShouldBe("years");
    }

    [Fact]
    public void A_retention_in_days_keeps_the_version_and_one_in_months_is_another_declaration()
    {
        // Arrange
        var inDays = Declarations.Variant(retention: TimeSpan.FromDays(396));
        var inMonths = Declarations.Variant(retention: RetentionPeriod.FromMonths(13));

        // Act
        var days = new PrivacyCatalog([inDays]).Version;
        var months = new PrivacyCatalog([inMonths]).Version;

        // Assert
        days.ShouldBe("3be168d952962e0f", userMessage: "a site that declares its retention in days keeps the consents its visitors stored");
        months.ShouldNotBe(days);
    }
}
