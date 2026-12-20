using System.Text;
using SharedKernel.InfrastructureInventory.Yaml.Tests.Unit;
using SharedKernel.Results;
using SharedKernel.Secrets;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Exercises the supported UTF-8 scalar values and their exact native Compose transport.</summary>
public sealed class ServicePasswordTests
{
    [Fact]
    public void Environment_values_preserve_dollars_quotes_backslashes_and_control_characters()
    {
        // Arrange
        var source = Encoding.UTF8.GetBytes("a$'\\\"=é\r\n\t");
        var buffer = new byte[source.Length * 2];

        // Act
        var length = ServicePasswords.Escape(source, buffer);

        // Assert
        Encoding.UTF8.GetString(buffer, 0, length).ShouldBe("a$$'\\\\\\\"=é\\r\\n\\t");
    }

    [Theory]
    [InlineData("")]
    [InlineData("0078")]
    [InlineData("7f")]
    [InlineData("ff")]
    public async Task Refuses_unsupported_database_passwords_without_returning_the_value(string hex)
    {
        // Arrange
        var databases = ServiceArtifactFixture.Site().Services.OfType<InfrastructureInventory.PostgresService>();

        // Act
        var result = await ServicePasswords.Read(databases, (_, _) => Task.FromResult(Result.Ok(SecretBytes.CopyOf(Convert.FromHexString(hex)))), TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
    }
}
