namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Pins which names are taken for credentials, so that no check prints the value under them.</summary>
public sealed class SecretNamesTests
{
    [Theory]
    [InlineData("password")]
    [InlineData("DB_PASSWORD")]
    [InlineData("passwd")]
    [InlineData("client_secret")]
    [InlineData("access_token")]
    [InlineData("credentials")]
    [InlineData("private")]
    [InlineData("PrivateData")]
    [InlineData("apikey")]
    [InlineData("api_key")]
    [InlineData("api-key")]
    [InlineData("authorization")]
    [InlineData("oauth")]
    [InlineData("ssh_key")]
    [InlineData("ssh-key")]
    [InlineData("tls.key")]
    [InlineData("signing_key")]
    [InlineData("monkey")]
    [InlineData("KEY")]
    public void A_name_that_holds_a_credential_is_recognised(string name)
    {
        // Act, Assert
        SecretNames.Looks(name).ShouldBeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("hostname")]
    [InlineData("port")]
    [InlineData("image")]
    [InlineData("keyboard")]
    [InlineData("keyring")]
    [InlineData("pass")]
    [InlineData("pri")]
    [InlineData("api")]
    [InlineData("tok")]
    [InlineData("cred")]
    [InlineData("secre")]
    [InlineData("user_name")]
    public void A_name_that_holds_no_credential_is_not(string name)
    {
        // Act, Assert
        SecretNames.Looks(name).ShouldBeFalse();
    }
}
