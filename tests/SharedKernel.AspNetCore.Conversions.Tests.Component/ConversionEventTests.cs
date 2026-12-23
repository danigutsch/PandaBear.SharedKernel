namespace SharedKernel.AspNetCore.Conversions.Tests.Component;

/// <summary>Tests the event: validation, hashing and normalisation, and that the visitor data stays out of text.</summary>
public sealed class ConversionEventTests
{
    private static readonly Uri Page = new("https://shop.test/done");
    private static readonly DateTimeOffset Now = new(2026, 12, 21, 10, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("Test@Example.com", "973dfe463ec85785f5f95af5ba3906eedb2d931c24e69824a89ea65dba4e813b")]
    [InlineData("  test@example.com\t", "973dfe463ec85785f5f95af5ba3906eedb2d931c24e69824a89ea65dba4e813b")]
    public void An_email_is_trimmed_and_lower_cased_before_it_is_hashed(string email, string expected)
    {
        // Act
        var conversion = new ConversionEvent("purchase", "id", Page, Now).WithEmail(email);

        // Assert
        conversion.HashedEmail.ShouldBe(expected);
    }

    [Theory]
    [InlineData("+55 (11) 91234-5678", "5511912345678")]
    [InlineData("5511912345678", "5511912345678")]
    public void A_phone_number_is_reduced_to_its_digits_before_it_is_hashed(string phone, string digits)
    {
        // Act
        var conversion = new ConversionEvent("purchase", "id", Page, Now).WithPhone(phone);
        var same = new ConversionEvent("purchase", "id", Page, Now).WithPhone(digits);

        // Assert
        conversion.HashedPhone.ShouldBe(same.HashedPhone);
        conversion.HashedPhone!.Length.ShouldBe(64);
        conversion.HashedPhone.ShouldNotContain(digits, StringComparison.Ordinal);
    }

    [Fact]
    public void A_blank_email_or_a_phone_without_digits_is_refused()
    {
        // Arrange
        var conversion = new ConversionEvent("purchase", "id", Page, Now);

        // Act, Assert
        Action refused1 = () => _ = conversion.WithEmail("  ");
        refused1.ShouldThrow<ArgumentException>();
        Action refused2 = () => _ = conversion.WithPhone("call me");
        refused2.ShouldThrow<ArgumentException>();
    }

    [Fact]
    public void ToString_prints_the_name_and_never_the_visitor_data()
    {
        // Arrange
        var conversion = new ConversionEvent("purchase", "order-9", Page, Now).WithEmail("secret.person@example.com").WithPhone("5511912345678");
        var delivery = new ConversionDelivery { Event = conversion, GaCookie = "GA1.1.1.2", ClientIp = System.Net.IPAddress.Loopback, UserAgent = "agent" };

        // Act
        var texts = new[] { conversion.ToString(), delivery.ToString() };

        // Assert
        texts[0].ShouldBe("ConversionEvent purchase");
        texts.ShouldAllSatisfy(text =>
        {
            text.ShouldNotContain("secret", StringComparison.Ordinal);
            text.ShouldNotContain(conversion.HashedEmail!, StringComparison.Ordinal);
            text.ShouldNotContain("127.0.0.1", StringComparison.Ordinal);
        });
    }

    [Fact]
    public void The_source_URL_loses_its_user_info_query_and_fragment()
    {
        // Act
        var conversion = new ConversionEvent("purchase", "id", new Uri("https://user:pw@shop.test/done?email=a@b.c#x"), Now);

        // Assert
        conversion.SourceUrl.AbsoluteUri.ShouldBe("https://shop.test/done");
    }

    [Theory]
    [InlineData("", "id")]
    [InlineData("1purchase", "id")]
    [InlineData("pur-chase", "id")]
    [InlineData("purchase", " ")]
    [InlineData("purchase", "has space")]
    public void A_malformed_name_or_ID_is_refused(string name, string eventId)
    {
        // Act
        Action create = () => _ = new ConversionEvent(name, eventId, Page, Now);

        // Assert
        create.ShouldThrow<ArgumentException>();
    }

    [Fact]
    public void A_name_over_40_characters_or_an_ID_over_100_is_refused()
    {
        // Act, Assert
        Action refused3 = () => _ = new ConversionEvent(new string('a', 41), "id", Page, Now);
        refused3.ShouldThrow<ArgumentException>();
        Action refused4 = () => _ = new ConversionEvent("purchase", new string('1', 101), Page, Now);
        refused4.ShouldThrow<ArgumentException>();
        new ConversionEvent(new string('a', 40), new string('1', 100), Page, Now).Name.Length.ShouldBe(40);
    }

    [Fact]
    public void A_relative_or_non_HTTP_source_URL_is_refused()
    {
        // Act, Assert
        Action refused5 = () => _ = new ConversionEvent("purchase", "id", new Uri("/done", UriKind.Relative), Now);
        refused5.ShouldThrow<ArgumentException>();
        Action refused6 = () => _ = new ConversionEvent("purchase", "id", new Uri("ftp://shop.test/done"), Now);
        refused6.ShouldThrow<ArgumentException>();
        Action refused7 = () => _ = new ConversionEvent("purchase", "id", null!, Now);
        refused7.ShouldThrow<ArgumentNullException>();
    }

    [Theory]
    [InlineData(10, null)]
    [InlineData(null, "EUR")]
    [InlineData(10, "eur")]
    [InlineData(10, "EURO")]
    public void A_value_needs_a_currency_of_three_upper_case_letters_and_the_currency_needs_a_value(int? value, string? currency)
    {
        // Act
        Action create = () => _ = new ConversionEvent("purchase", "id", Page, Now, value: value, currency: currency);

        // Assert
        create.ShouldThrow<ArgumentException>();
    }

    [Fact]
    public void A_negative_value_is_refused()
    {
        // Act
        Action create = () => _ = new ConversionEvent("purchase", "id", Page, Now, value: -1m, currency: "EUR");

        // Assert
        create.ShouldThrow<ArgumentOutOfRangeException>();
    }
}
