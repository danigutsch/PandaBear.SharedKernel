using SharedKernel.InfrastructureInventory;
using SharedKernel.Secrets;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Pins which decrypted values may enter the native dotenv channel and what happens to refused ones.</summary>
public sealed class ServicePasswordValidationTests
{
    private const string Refusal = "A service credential must be a nonempty UTF-8 scalar with supported control characters.";

    [Theory]
    [InlineData(1, true)]
    [InlineData(65_535, true)]
    [InlineData(65_536, true)]
    [InlineData(65_537, false)]
    public async Task The_length_limit_is_inclusive_of_65536_bytes(int length, bool accepted)
    {
        // Arrange
        var result = await ServicePasswordSamples.ReadLogs(new string('a', length).Select(c => (byte)c).ToArray());

        // Act
        using var owned_result = ServicePasswordSamples.Own(result);

        // Assert
        result.IsSuccess.ShouldBe(accepted);
    }

    [Theory]
    [InlineData(0x0d)]
    [InlineData(0x0a)]
    [InlineData(0x09)]
    [InlineData(0x20)]
    [InlineData(0x7e)]
    [InlineData(0x80 - 0x80 + 0x41)]
    public async Task Printable_bytes_and_the_three_supported_controls_are_accepted(int value)
    {
        // Arrange
        var result = await ServicePasswordSamples.ReadLogs([(byte)value]);

        // Act
        using var owned_result = ServicePasswordSamples.Own(result);

        // Assert
        result.IsSuccess.ShouldBeTrue();
    }

    [Theory]
    [InlineData(0x01)]
    [InlineData(0x08)]
    [InlineData(0x0b)]
    [InlineData(0x0c)]
    [InlineData(0x0e)]
    [InlineData(0x1f)]
    [InlineData(0x7f)]
    public async Task Other_control_bytes_are_refused_with_the_exact_verdict(int value)
    {
        // Arrange
        var result = await ServicePasswordSamples.ReadLogs([0x41, (byte)value, 0x42]);

        // Act
        using var owned_result = ServicePasswordSamples.Own(result);

        // Assert
        result.IsFailure.ShouldBeTrue();
        ServicePasswordSamples.Detail(result).ShouldBe(Refusal);
    }

    [Fact]
    public async Task Multibyte_utf8_scalars_are_accepted_and_malformed_sequences_refused()
    {
        // Arrange
        var good = await ServicePasswordSamples.ReadLogs(ServicePasswordSamples.Utf8("päss€"));
        using var owned_good = ServicePasswordSamples.Own(good);
        var bad = await ServicePasswordSamples.ReadLogs([0xc3, 0x28]);

        // Act
        using var owned_bad = ServicePasswordSamples.Own(bad);

        // Assert
        good.IsSuccess.ShouldBeTrue();
        bad.IsFailure.ShouldBeTrue();
    }

    [Fact]
    public async Task A_refused_value_is_disposed_and_never_echoed()
    {
        // Arrange
        var issued = new List<SecretBytes>();

        var result = await ServicePasswordSamples.ReadLogs(ServicePasswordSamples.Utf8("sw0rdfish\u0001"), issued);

        // Act
        using var owned_result = ServicePasswordSamples.Own(result);

        // Assert
        result.IsFailure.ShouldBeTrue();
        ServicePasswordSamples.Detail(result).ShouldNotContain("sw0rdfish", StringComparison.Ordinal);
        issued.ShouldHaveSingleItem().IsDisposed.ShouldBeTrue();
    }

    [Fact]
    public async Task An_accepted_value_stays_usable_until_the_set_is_disposed()
    {
        // Arrange
        var issued = new List<SecretBytes>();

        // Act
        var result = await ServicePasswordSamples.ReadLogs(ServicePasswordSamples.Utf8("kept"), issued);

        // Assert
        issued.ShouldHaveSingleItem().IsDisposed.ShouldBeFalse();
        result.Value.Dispose();

        issued[0].IsDisposed.ShouldBeTrue();
    }

    [Fact]
    public async Task A_failed_decryption_reports_the_exact_verdict_and_releases_earlier_values()
    {
        // Arrange
        var issued = new List<SecretBytes>();
        var values = new Dictionary<string, byte[]>(StringComparer.Ordinal) { ["vault.sops.yaml#sign"] = ServicePasswordSamples.Utf8("one") };

        var result = await ServicePasswords.Read([ServicePasswordSamples.Identity()], ServicePasswordSamples.Decrypting(values, issued), TestContext.Current.CancellationToken);

        // Act
        using var owned_result = ServicePasswordSamples.Own(result);

        // Assert
        result.IsFailure.ShouldBeTrue();
        ServicePasswordSamples.Detail(result).ShouldBe("A declared service credential could not be decrypted.");
        issued.ShouldHaveSingleItem().IsDisposed.ShouldBeTrue();
    }

    [Fact]
    public async Task Services_without_credentials_need_neither_an_executable_nor_an_identity()
    {
        // Arrange
        var service = new ForgejoService("plain", "host", "/srv/test/plain", "store", "lan", 3000);
        var result = await ServicePasswords.Read([service], "/does/not/matter", string.Empty, TestContext.Current.CancellationToken);

        // Act
        using var owned_result = ServicePasswordSamples.Own(result);

        // Assert
        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task A_missing_identity_file_path_is_refused_before_any_decryption_with_the_exact_verdict()
    {
        // Arrange
        var result = await ServicePasswords.Read([ServicePasswordSamples.Logs], "/does/not/matter", string.Empty, TestContext.Current.CancellationToken);

        // Act
        using var owned_result = ServicePasswordSamples.Own(result);

        // Assert
        result.IsFailure.ShouldBeTrue();
        ServicePasswordSamples.Detail(result).ShouldBe("Apply requires an available SOPS executable and an age identity file.");
    }
}
