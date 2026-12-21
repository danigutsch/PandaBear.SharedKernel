using System.Text;

namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>Guards the check of webhook signatures with the example that GitHub publishes.</summary>
public sealed class WebhookSignatureTests
{
    private const string Secret = "It's a Secret to Everybody";
    private const string Signature = "sha256=757107ea0eb2509fc211221cce984b8a37570b6d7586c22c46f4379c8b043e17";
    private static readonly byte[] Body = Encoding.UTF8.GetBytes("Hello, World!");

    [Fact]
    public void The_published_example_is_valid()
    {
        // Act, Assert
        WebhookSignature.IsValid(Body, Signature, Secret).ShouldBeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("sha256=")]
    [InlineData("757107ea0eb2509fc211221cce984b8a37570b6d7586c22c46f4379c8b043e17")]
    [InlineData("sha1=757107ea0eb2509fc211221cce984b8a37570b6d7586c22c46f4379c8b043e17")]
    [InlineData("sha256=757107ea0eb2509fc211221cce984b8a37570b6d7586c22c46f4379c8b043e18")]
    [InlineData("sha256=757107ea0eb2509fc211221cce984b8a37570b6d7586c22c46f4379c8b043e1")]
    [InlineData("sha256=zz7107ea0eb2509fc211221cce984b8a37570b6d7586c22c46f4379c8b043e17")]
    public void Another_signature_is_refused(string? signature)
    {
        // Act, Assert
        WebhookSignature.IsValid(Body, signature, Secret).ShouldBeFalse();
    }

    [Fact]
    public void A_changed_body_or_another_secret_is_refused()
    {
        // Act
        var changed = WebhookSignature.IsValid(Encoding.UTF8.GetBytes("Hello, World?"), Signature, Secret);
        var otherSecret = WebhookSignature.IsValid(Body, Signature, "another");

        // Assert
        changed.ShouldBeFalse();
        otherSecret.ShouldBeFalse();
    }

    [Fact]
    public void A_blank_secret_is_an_error_and_not_a_signature_that_anyone_can_make()
    {
        // Act
        Action check = () => WebhookSignature.IsValid(Body, Signature, " ");

        // Assert
        check.ShouldThrow<ArgumentException>().ParamName.ShouldBe("secret");
    }
}
