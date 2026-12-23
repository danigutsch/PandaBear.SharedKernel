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

    [Theory]
    [InlineData("Jane.Doe@Gmail.com", "d6117306485ed0e50afab3ac871e98f81699151f30281527d63ff5f233656c69")]
    [InlineData("  j.a.n.e.doe@gmail.com\t", "d6117306485ed0e50afab3ac871e98f81699151f30281527d63ff5f233656c69")]
    [InlineData("janedoe@gmail.com", "d6117306485ed0e50afab3ac871e98f81699151f30281527d63ff5f233656c69")]
    [InlineData("Jane.Doe@GoogleMail.com", "338abf9ef1c8793cadc7bcf51ed595338eb727ed9e06ce3d91d566d60b975937")]
    [InlineData(" Jane.Doe@Example.COM ", "86e0b9e56c17cc4d12387e1949b85053fbe73bc3ce5a1188713a9d300cc6133d")]
    [InlineData("jane.doe @example.com", "86e0b9e56c17cc4d12387e1949b85053fbe73bc3ce5a1188713a9d300cc6133d")]
    public void An_email_for_google_loses_its_spaces_its_upper_case_and_for_gmail_the_dots_before_the_at_sign(string email, string expected)
    {
        // Act
        var conversion = new ConversionEvent("purchase", "id", Page, Now).WithEmail(email);

        // Assert
        conversion.GoogleHashedEmail.ShouldBe(expected);
    }

    [Theory]
    [InlineData("+1 (650) 555-1212", "1e231c66011e7a2d867a9cfae267a6aff103cf4913640b6e71a99850fc0ffbc8")]
    [InlineData("16505551212", "1e231c66011e7a2d867a9cfae267a6aff103cf4913640b6e71a99850fc0ffbc8")]
    [InlineData("1-650-555-1212", "1e231c66011e7a2d867a9cfae267a6aff103cf4913640b6e71a99850fc0ffbc8")]
    [InlineData(" +351 912 345 678 ", "00839c79aea2116c94def9e14c0493fa0801add3ffb50434478082030ab88e11")]
    [InlineData("351.912.345.678", "00839c79aea2116c94def9e14c0493fa0801add3ffb50434478082030ab88e11")]
    public void A_phone_number_for_google_is_a_plus_sign_and_its_digits(string phone, string expected)
    {
        // Act
        var conversion = new ConversionEvent("purchase", "id", Page, Now).WithPhone(phone);

        // Assert
        conversion.GoogleHashedPhone.ShouldBe(expected);
    }

    [Fact]
    public void The_hashes_for_meta_keep_the_gmail_dots_and_have_no_plus_sign()
    {
        // Act
        var conversion = new ConversionEvent("purchase", "id", Page, Now).WithEmail("Jane.Doe@gmail.com").WithPhone("+1 (650) 555-1212");

        // Assert
        conversion.HashedEmail.ShouldBe("831f6494ad6be4fcb3a724c3d5fef22d3ceffa3c62ef3a7984e45a0ea177f982");
        conversion.HashedPhone.ShouldBe("e323ec626319ca94ee8bff2e4c87cf613be6ea19919ed1364124e16807ab3176");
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
            text.ShouldNotContain(conversion.GoogleHashedEmail!, StringComparison.Ordinal);
            text.ShouldNotContain(conversion.GoogleHashedPhone!, StringComparison.Ordinal);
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
