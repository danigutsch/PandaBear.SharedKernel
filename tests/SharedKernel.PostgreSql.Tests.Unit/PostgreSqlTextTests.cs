namespace SharedKernel.PostgreSql.Tests.Unit;

/// <summary>Tests the cleanup that makes any string storable as PostgreSQL text.</summary>
public sealed class PostgreSqlTextTests
{
    private const string Replacement = SurrogatePattern.Replacement;
    private const string Pair = SurrogatePattern.High + SurrogatePattern.Low;
    private const string High = SurrogatePattern.High;
    private const string Low = SurrogatePattern.Low;

    [Theory]
    [InlineData("")]
    [InlineData("plain text")]
    [InlineData("tab\tline\nfeed\u0001")]
    [InlineData("é ü 漢字 \uFFFD \uFFFF")]
    [InlineData(Pair)]
    [InlineData("a" + Pair + "b" + Pair)]
    public void ToStorable_returns_the_same_instance_when_nothing_changes(string value)
    {
        // Act
        var storable = PostgreSqlText.ToStorable(value);

        // Assert
        storable.ShouldBeSameAs(value);
        PostgreSqlText.IsStorable(value).ShouldBeTrue();
    }

    [Fact]
    public void ToStorable_returns_null_for_null()
    {
        // Act
        var storable = PostgreSqlText.ToStorable(null);

        // Assert
        storable.ShouldBeNull();
    }

    [Theory]
    [InlineData("\0", "")]
    [InlineData("\0\0\0", "")]
    [InlineData("a\0b", "ab")]
    [InlineData("\0start", "start")]
    [InlineData("end\0", "end")]
    public void ToStorable_removes_nul(string value, string expected)
    {
        // Act
        var storable = PostgreSqlText.ToStorable(value);

        // Assert
        storable.ShouldBe(expected);
        PostgreSqlText.IsStorable(value).ShouldBeFalse();
    }

    [Theory]
    [InlineData("H", "R")]
    [InlineData("aH", "aR")]
    [InlineData("Hb", "Rb")]
    [InlineData("HHL", "RHL")]
    public void ToStorable_replaces_a_lone_high_surrogate(string pattern, string expectedPattern)
    {
        // Arrange
        var value = SurrogatePattern.Text(pattern);

        // Act
        var storable = PostgreSqlText.ToStorable(value);

        // Assert
        storable.ShouldBe(SurrogatePattern.Text(expectedPattern));
        PostgreSqlText.IsStorable(value).ShouldBeFalse();
    }

    [Theory]
    [InlineData("L", "R")]
    [InlineData("aL", "aR")]
    [InlineData("Lb", "Rb")]
    [InlineData("LH", "RR")]
    [InlineData("HLL", "HLR")]
    public void ToStorable_replaces_a_lone_low_surrogate(string pattern, string expectedPattern)
    {
        // Arrange
        var value = SurrogatePattern.Text(pattern);

        // Act
        var storable = PostgreSqlText.ToStorable(value);

        // Assert
        storable.ShouldBe(SurrogatePattern.Text(expectedPattern));
        PostgreSqlText.IsStorable(value).ShouldBeFalse();
    }

    [Theory]
    [InlineData("a0HLH0bLc0", "aHLRbRc")]
    [InlineData("H0L", "RR")]
    [InlineData("0HL0", "HL")]
    [InlineData("0H0", "R")]
    public void ToStorable_cleans_mixed_input(string pattern, string expectedPattern)
    {
        // Arrange
        var value = SurrogatePattern.Text(pattern);

        // Act
        var storable = PostgreSqlText.ToStorable(value);

        // Assert
        storable.ShouldBe(SurrogatePattern.Text(expectedPattern));
        PostgreSqlText.IsStorable(storable).ShouldBeTrue();
    }

    [Fact]
    public void ToStorable_result_survives_a_utf8_round_trip_unchanged()
    {
        // Arrange
        var value = "x\0" + High + "y" + Low + Pair;

        // Act
        var storable = PostgreSqlText.ToStorable(value);

        // Assert
        var utf8 = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);
        utf8.GetString(utf8.GetBytes(storable)).ShouldBe(storable);
        storable.Contains('\0', StringComparison.Ordinal).ShouldBeFalse();
    }

    [Fact]
    public void ToStorable_does_not_allocate_when_nothing_changes()
    {
        // Arrange
        var value = new string('a', 4096) + Pair;
        PostgreSqlText.ToStorable(value);
        var before = GC.GetAllocatedBytesForCurrentThread();

        // Act
        var storable = PostgreSqlText.ToStorable(value);

        // Assert
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        allocated.ShouldBe(0L);
        storable.ShouldBeSameAs(value);
    }

    [Fact]
    public void TryWriteStorable_writes_the_cleaned_text_without_allocating()
    {
        // Arrange
        var source = ("a\0" + High + "b" + Pair).AsSpan();
        Span<char> destination = stackalloc char[source.Length];
        PostgreSqlText.TryWriteStorable(source, destination, out _);
        var before = GC.GetAllocatedBytesForCurrentThread();

        // Act
        var written = PostgreSqlText.TryWriteStorable(source, destination, out var charsWritten);

        // Assert
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        written.ShouldBeTrue();
        destination[..charsWritten].ToString().ShouldBe("a" + Replacement + "b" + Pair);
        allocated.ShouldBe(0L);
    }

    [Fact]
    public void TryWriteStorable_accepts_a_destination_that_holds_exactly_the_cleaned_text()
    {
        // Arrange
        var source = "a\0\0b".AsSpan();
        Span<char> destination = stackalloc char[2];

        // Act
        var written = PostgreSqlText.TryWriteStorable(source, destination, out var charsWritten);

        // Assert
        written.ShouldBeTrue();
        destination[..charsWritten].ToString().ShouldBe("ab");
    }

    [Fact]
    public void TryWriteStorable_cleans_a_buffer_in_place()
    {
        // Arrange
        Span<char> buffer = ['a', '\0', '\uD83D', 'b'];

        // Act
        var written = PostgreSqlText.TryWriteStorable(buffer, buffer, out var charsWritten);

        // Assert
        written.ShouldBeTrue();
        buffer[..charsWritten].ToString().ShouldBe("a" + Replacement + "b");
    }

    [Fact]
    public void TryWriteStorable_refuses_a_destination_that_is_too_small_and_writes_nothing()
    {
        // Arrange
        var source = "a\0bc".AsSpan();
        Span<char> destination = ['x', 'x'];

        // Act
        var written = PostgreSqlText.TryWriteStorable(source, destination, out var charsWritten);

        // Assert
        written.ShouldBeFalse();
        charsWritten.ShouldBe(0);
        destination.ToString().ShouldBe("xx");
    }
}
