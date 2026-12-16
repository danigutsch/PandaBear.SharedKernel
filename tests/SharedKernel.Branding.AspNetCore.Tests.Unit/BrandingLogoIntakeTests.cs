using SharedKernel.MalwareScanning;
using SharedKernel.Results;

namespace SharedKernel.Branding.AspNetCore.Tests.Unit;

/// <summary>Tests that the logo intake runs the shared image intake: the scan comes first, then the structure checks.</summary>
public sealed class BrandingLogoIntakeTests
{
    private static readonly byte[] Png = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    [Fact]
    public async Task A_valid_png_becomes_a_logo_after_a_scan_of_the_raw_bytes()
    {
        // Arrange
        var scanner = new RecordingScanner();
        var intake = LogoIntakes.Create(scanner);
        using var upload = new MemoryStream(Png);

        // Act
        var result = await intake.Process(upload, "image/png", TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        scanner.Scanned.ShouldBe(Png);
    }

    [Fact]
    public async Task Bytes_that_are_not_an_image_are_scanned_before_they_are_refused()
    {
        // Arrange
        var scanner = new RecordingScanner(MalwareScanResult.Rejected);
        var intake = LogoIntakes.Create(scanner);
        using var upload = new MemoryStream([1, 2, 3, 4]);

        // Act
        var result = await intake.Process(upload, "image/png", TestContext.Current.CancellationToken);

        // Assert
        result.Status.ShouldBe(ResultStatus.Invalid);
        scanner.Scanned.ShouldBe([1, 2, 3, 4]);
        result.ErrorDetails.ShouldNotBeNull().ValidationErrors.ShouldNotBeNull().Values.ShouldHaveSingleItem().ShouldBe(["Logo did not pass security scanning."]);
    }

    [Fact]
    public async Task Bytes_that_are_not_an_image_and_pass_the_scan_do_not_match_the_declared_type()
    {
        // Arrange
        var intake = LogoIntakes.Create(new RecordingScanner());
        using var upload = new MemoryStream([1, 2, 3, 4]);

        // Act
        var result = await intake.Process(upload, "image/png", TestContext.Current.CancellationToken);

        // Assert
        result.Status.ShouldBe(ResultStatus.Invalid);
        result.ErrorDetails.ShouldNotBeNull().ValidationErrors.ShouldNotBeNull().Values.ShouldHaveSingleItem().ShouldBe(["Logo content does not match its declared image type."]);
    }

    [Fact]
    public async Task A_scanner_that_throws_makes_the_intake_unavailable()
    {
        // Arrange
        var intake = LogoIntakes.Create(new RecordingScanner(failure: new InvalidOperationException("scanner down")));
        using var upload = new MemoryStream(Png);

        // Act
        var result = await intake.Process(upload, "image/png", TestContext.Current.CancellationToken);

        // Assert
        result.Status.ShouldBe(ResultStatus.Unavailable);
    }

    [Fact]
    public async Task A_declared_type_other_than_png_jpeg_or_webp_is_refused_before_the_scan()
    {
        // Arrange
        var scanner = new RecordingScanner();
        var intake = LogoIntakes.Create(scanner);
        using var upload = new MemoryStream(Png);

        // Act
        var result = await intake.Process(upload, "image/gif", TestContext.Current.CancellationToken);

        // Assert
        result.Status.ShouldBe(ResultStatus.Invalid);
        scanner.Scanned.ShouldBeNull();
    }

    [Fact]
    public async Task An_empty_upload_is_refused_with_the_length_bounds()
    {
        // Arrange
        var intake = LogoIntakes.Create(new RecordingScanner());
        using var upload = new MemoryStream();

        // Act
        var result = await intake.Process(upload, "image/png", TestContext.Current.CancellationToken);

        // Assert
        result.Status.ShouldBe(ResultStatus.Invalid);
        result.ErrorDetails.ShouldNotBeNull().ValidationErrors.ShouldNotBeNull().Values.ShouldHaveSingleItem().ShouldBe(["Logo must be between 1 and 1048576 bytes."]);
    }
}
