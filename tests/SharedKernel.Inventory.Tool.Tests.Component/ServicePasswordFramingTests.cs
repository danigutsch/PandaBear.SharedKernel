using System.Text;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Pins the exact bytes handed to the native deployment channel and to the probes.</summary>
public sealed class ServicePasswordFramingTests
{
    [Fact]
    public async Task The_frame_is_the_compose_bytes_then_assets_then_one_quoted_line_per_value()
    {
        // Arrange
        var values = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["vault.sops.yaml#sign"] = ServicePasswordSamples.Utf8("s$g"),
            ["vault.sops.yaml#other"] = ServicePasswordSamples.Utf8("o\"t\n"),
            ["vault.sops.yaml#token"] = ServicePasswordSamples.Utf8("tk")
        };
        var read = await ServicePasswords.Read([ServicePasswordSamples.Identity()], ServicePasswordSamples.Decrypting(values), TestContext.Current.CancellationToken);
        using var passwords = read.Value;

        // Act
        var frame = passwords.Frame("compose\n"u8, [[(byte)'A', (byte)'B'], [(byte)'C']]);

        // Assert
        Encoding.UTF8.GetString(frame).ShouldBe("compose\nABC" + "SIGN_KEY=\"s$$g\"\nOTHER_PASS=\"o\\\"t\\n\"\nADMIN_TOKEN=\"tk\"\n");
    }

    [Fact]
    public async Task The_frame_without_assets_has_the_exact_length_even_when_nothing_is_escaped()
    {
        // Arrange
        var read = await ServicePasswordSamples.ReadLogs(ServicePasswordSamples.Utf8("plain"));
        using var passwords = read.Value;

        // Act
        var frame = passwords.Frame("x"u8);

        // Assert
        Encoding.UTF8.GetString(frame).ShouldBe("xLOG_PASS=\"plain\"\n");
        frame.Length.ShouldBe(1 + "LOG_PASS=\"plain\"\n".Length);
    }

    [Fact]
    public async Task The_frame_holds_values_whose_every_byte_needs_an_escape()
    {
        // Act
        var read = await ServicePasswordSamples.ReadLogs(ServicePasswordSamples.Utf8("$$$$"));
        using var passwords = read.Value;

        // Assert
        Encoding.UTF8.GetString(passwords.Frame([])).ShouldBe("LOG_PASS=\"$$$$$$$$\"\n");
    }

    [Fact]
    public async Task The_logs_header_is_one_basic_authorization_line_for_the_declared_user()
    {
        // Arrange
        var read = await ServicePasswordSamples.ReadLogs(ServicePasswordSamples.Utf8("pw:1"));
        using var passwords = read.Value;

        // Act
        var header = passwords.ForLogs(ServicePasswordSamples.Logs);

        // Assert
        Encoding.UTF8.GetString(header).ShouldBe("header = \"Authorization: Basic " + Convert.ToBase64String("reader:pw:1"u8) + "\"\n");
    }

    [Fact]
    public async Task A_copied_password_is_an_independent_buffer_of_the_exact_bytes()
    {
        // Arrange
        var read = await ServicePasswordSamples.ReadLogs(ServicePasswordSamples.Utf8("abc"));
        using var passwords = read.Value;

        var first = passwords.Copy(ServicePasswordSamples.Logs.Password);

        // Act
        first[0] = (byte)'z';

        // Assert
        first.ShouldBe("zbc"u8.ToArray());
        passwords.Copy(ServicePasswordSamples.Logs.Password).ShouldBe("abc"u8.ToArray());
    }

    [Fact]
    public async Task The_operator_token_is_the_value_bound_to_the_admin_token_variable()
    {
        // Arrange
        var values = new Dictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["vault.sops.yaml#sign"] = ServicePasswordSamples.Utf8("signing"),
            ["vault.sops.yaml#other"] = ServicePasswordSamples.Utf8("other"),
            ["vault.sops.yaml#token"] = ServicePasswordSamples.Utf8("the-token")
        };
        var identity = ServicePasswordSamples.Identity();

        // Act
        var read = await ServicePasswords.Read([identity], ServicePasswordSamples.Decrypting(values), TestContext.Current.CancellationToken);
        using var passwords = read.Value;

        // Assert
        passwords.OperatorToken(identity).RevealUtf8().ShouldBe("the-token");
    }
}
