namespace SharedKernel.Idempotency.Abstractions.Tests.Unit;

/// <summary>
/// Tests IdempotencyKey, IdempotencyScope and IdempotencyOperation value semantics.
/// </summary>
public sealed class IdempotencyValueTests
{
    [Fact]
    public void Key_from_trims_value()
    {
        // Arrange
        const string value = " message-123 ";

        // Act
        var key = IdempotencyKey.From(value);

        // Assert
        key.Value.ShouldBe("message-123");
        key.ToString().ShouldBe("message-123");
    }

    [Fact]
    public void Key_from_rejects_null_value()
    {
        // Arrange
        string? value = null;

        // Act, Assert
        ShouldAssertionExtensions.ShouldThrow<ArgumentNullException>((Func<object?>)(() => IdempotencyKey.From(value)));
    }

    [Fact]
    public void Key_default_instance_rejects_value_access()
    {
        // Arrange
        var key = default(IdempotencyKey);

        // Act
        var value = ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>((Func<object?>)(() => key.Value));
        var text = ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>((Func<object?>)(() => key.ToString()));

        // Assert
        value.Message.ShouldBe("IdempotencyKey must be created through IdempotencyKey.From before it can be used.");
        text.Message.ShouldBe(value.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Key_from_rejects_blank_values(string value)
    {
        // Act
        var exception = ShouldAssertionExtensions.ShouldThrow<ArgumentException>((Func<object?>)(() => IdempotencyKey.From(value)));

        // Assert
        exception.ParamName.ShouldBe("value");
        exception.Message.ShouldStartWith("Idempotency keys cannot be empty or whitespace.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("8e03978e-40d5-43e8-bc93-6894a57f9324")]
    [InlineData("01JY8WMTF8SP5HW8XYCEV2Z2FR")]
    [InlineData("request_123:retry.1")]
    public void Key_from_accepts_opaque_token_values(string value)
    {
        // Act
        var key = IdempotencyKey.From(value);

        // Assert
        key.Value.ShouldBe(value);
    }

    [Fact]
    public void Key_try_from_returns_a_normalized_key_for_a_valid_external_value()
    {
        // Arrange
        const string value = " request_123:retry.1 ";

        // Act
        var parsed = IdempotencyKey.TryFrom(value, out var key);

        // Assert
        parsed.ShouldBeTrue();
        key.Value.ShouldBe("request_123:retry.1");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("key with spaces")]
    [InlineData("key/with/slashes")]
    public void Key_try_from_returns_false_for_invalid_external_values(string? value)
    {
        // Act
        var parsed = IdempotencyKey.TryFrom(value, out var key);

        // Assert
        parsed.ShouldBeFalse();
        key.ShouldBe(default);
    }

    [Theory]
    [InlineData("key with spaces")]
    [InlineData("key/with/slashes")]
    [InlineData("key@domain")]
    [InlineData("key#fragment")]
    public void Key_from_rejects_values_outside_token_format(string value)
    {
        // Act
        var exception = ShouldAssertionExtensions.ShouldThrow<ArgumentException>((Func<object?>)(() => IdempotencyKey.From(value)));

        // Assert
        exception.ParamName.ShouldBe("value");
        exception.Message.ShouldStartWith(
            "Idempotency keys must be 1 to 255 characters and contain only letters, digits, '.', '_', ':', or '-'.", StringComparison.Ordinal);
    }

    [Fact]
    public void Key_from_rejects_values_longer_than_255_characters()
    {
        // Arrange
        var value = new string('a', 256);

        // Act, Assert
        ShouldAssertionExtensions.ShouldThrow<ArgumentException>((Func<object?>)(() => IdempotencyKey.From(value)));
    }

    [Fact]
    public void Scope_from_trims_value()
    {
        // Arrange
        const string value = " inbox:tour-created ";

        // Act
        var scope = IdempotencyScope.From(value);

        // Assert
        scope.Value.ShouldBe("inbox:tour-created");
        scope.ToString().ShouldBe("inbox:tour-created");
    }

    [Fact]
    public void Scope_from_rejects_null_value()
    {
        // Arrange
        string? value = null;

        // Act, Assert
        ShouldAssertionExtensions.ShouldThrow<ArgumentNullException>((Func<object?>)(() => IdempotencyScope.From(value)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Scope_from_rejects_blank_values(string value)
    {
        // Act
        var exception = ShouldAssertionExtensions.ShouldThrow<ArgumentException>((Func<object?>)(() => IdempotencyScope.From(value)));

        // Assert
        exception.ParamName.ShouldBe("value");
        exception.Message.ShouldStartWith("Idempotency scopes cannot be empty or whitespace.", StringComparison.Ordinal);
    }

    [Fact]
    public void Scope_default_instance_rejects_value_access()
    {
        // Arrange
        var scope = default(IdempotencyScope);

        // Act
        var value = ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>((Func<object?>)(() => scope.Value));
        var text = ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>((Func<object?>)(() => scope.ToString()));

        // Assert
        value.Message.ShouldBe("IdempotencyScope must be created through IdempotencyScope.From before it can be used.");
        text.Message.ShouldBe(value.Message);
    }

    [Fact]
    public void Operation_combines_scope_and_key()
    {
        // Arrange
        var scope = IdempotencyScope.From("projection:catalog-tour");
        var key = IdempotencyKey.From("event-42");

        // Act
        var operation = new IdempotencyOperation(scope, key);

        // Assert
        operation.Scope.ShouldBe(scope);
        operation.Key.ShouldBe(key);
    }
}
