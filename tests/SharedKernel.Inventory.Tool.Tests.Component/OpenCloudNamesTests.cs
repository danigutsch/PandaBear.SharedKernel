namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves the name, origin and duration rules that keep unsafe text out of requests and credentials.</summary>
public sealed class OpenCloudNamesTests
{
    [Theory]
    [InlineData("alice", true)]
    [InlineData("first.last_1-x@example.test", true)]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("a b", false)]
    [InlineData("a:b", false)]
    [InlineData("a/b", false)]
    [InlineData("é", false)]
    public void An_account_name_is_limited_to_safe_characters(string? value, bool expected)
    {
        // Act, Assert
        OpenCloudNames.IsUser(value).ShouldBe(expected);
    }

    [Fact]
    public void An_account_name_longer_than_sixty_four_characters_is_refused()
    {
        // Act, Assert
        OpenCloudNames.IsUser(new string('a', 64)).ShouldBeTrue();
        OpenCloudNames.IsUser(new string('a', 65)).ShouldBeFalse();
    }

    [Theory]
    [InlineData("OC_TOKEN", true)]
    [InlineData("_x1", true)]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("1A", false)]
    [InlineData("A-B", false)]
    [InlineData("A=B", false)]
    public void A_reference_is_a_portable_environment_variable_name(string? value, bool expected)
    {
        // Act, Assert
        OpenCloudNames.IsReference(value).ShouldBe(expected);
    }

    [Theory]
    [InlineData("5h", true)]
    [InlineData("8760h", true)]
    [InlineData("90m", true)]
    [InlineData(null, false)]
    [InlineData("h", false)]
    [InlineData("0h", false)]
    [InlineData("5", false)]
    [InlineData("5d", false)]
    [InlineData("-5h", false)]
    [InlineData("1.5h", false)]
    [InlineData("123456789h", false)]
    public void An_expiry_is_a_positive_number_of_minutes_or_hours(string? value, bool expected)
    {
        // Act, Assert
        OpenCloudNames.IsExpiry(value).ShouldBe(expected);
    }

    [Theory]
    [InlineData("https://cloud.example.test/", true)]
    [InlineData("https://cloud.example.test:8443/", true)]
    [InlineData("http://127.0.0.1:9200/", true)]
    [InlineData("http://localhost/", true)]
    [InlineData("http://cloud.example.test/", false)]
    [InlineData("https://cloud.example.test", true)]
    [InlineData("https://cloud.example.test/dir/", false)]
    [InlineData("https://u@cloud.example.test/", false)]
    [InlineData("https://cloud.example.test/?x", false)]
    [InlineData("https://cloud.example.test/#x", false)]
    [InlineData("ftp://cloud.example.test/", false)]
    [InlineData("cloud.example.test", false)]
    [InlineData(null, false)]
    public void An_origin_must_be_secure_and_carry_no_credentials_path_query_or_fragment(string? value, bool expected)
    {
        // Act
        var accepted = OpenCloudNames.Origin(value) is not null;

        // Assert
        accepted.ShouldBe(expected);
    }

    [Theory]
    [InlineData(1, true)]
    [InlineData(0.25, true)]
    [InlineData(0, false)]
    [InlineData(-1, false)]
    [InlineData(double.NaN, false)]
    [InlineData(double.PositiveInfinity, false)]
    [InlineData(5_000_000_000, false)]
    public void A_deadline_is_positive_finite_and_within_the_timer_range(double seconds, bool expected)
    {
        // Act
        var accepted = OpenCloudNames.Deadline(seconds) is not null;

        // Assert
        accepted.ShouldBe(expected);
    }
}
