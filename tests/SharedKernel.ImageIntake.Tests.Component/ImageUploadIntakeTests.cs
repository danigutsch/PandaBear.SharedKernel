using ImageMagick;
using SharedKernel.ImageProcessing;
using SharedKernel.MalwareScanning;

namespace SharedKernel.ImageIntake.Tests.Component;

/// <summary>Tests the safe order and the typed outcomes of the image upload intake.</summary>
public sealed class ImageUploadIntakeTests
{
    [Theory]
    [InlineData(MagickFormat.Png, "image/png", "png")]
    [InlineData(MagickFormat.Jpeg, "image/jpeg", "jpg")]
    [InlineData(MagickFormat.WebP, "image/webp", "webp")]
    public async Task A_valid_image_is_accepted_with_its_media_type_and_size(MagickFormat format, string declared, string extension)
    {
        // Arrange
        using var upload = new MemoryStream(UploadImages.Create(40, 20, format));
        var scanner = new ScriptedScanner();

        // Act
        var result = await ImageUploadIntake.Process(upload, declared, scanner, IntakeOptions.Create(), TestContext.Current.CancellationToken);

        // Assert
        result.Status.ShouldBe(ImageIntakeStatus.Accepted);
        result.IsAccepted.ShouldBeTrue();
        var image = result.Image.ShouldNotBeNull();
        image.MediaType.MediaType.ShouldBe(declared);
        image.MediaType.FileExtension.ShouldBe(extension);
        image.Width.ShouldBe(40);
        image.Height.ShouldBe(20);
        image.ScanVerdict.ShouldBe(UploadScanVerdict.Passed);
        image.Bytes.IsEmpty.ShouldBeFalse();
    }

    [Fact]
    public async Task The_scanner_sees_the_raw_upload_before_it_is_sanitized()
    {
        // Arrange
        var raw = UploadImages.CreateJpegWithProfile(32, 32);
        using var upload = new MemoryStream(raw);
        var scanner = new ScriptedScanner();

        // Act
        var result = await ImageUploadIntake.Process(upload, "image/jpeg", scanner, IntakeOptions.Create(), TestContext.Current.CancellationToken);

        // Assert
        scanner.ScannedBytes.ShouldBe(raw);
        var image = result.Image.ShouldNotBeNull();
        image.MetadataRemoved.ShouldBeTrue();
        image.Bytes.ToArray().ShouldNotBe(raw);
    }

    [Fact]
    public async Task A_rejected_scan_stops_the_intake_before_sanitizing()
    {
        // Arrange
        using var upload = new MemoryStream(UploadImages.Create(16, 16, MagickFormat.Png));
        var stages = new List<ImageIntakeStage>();
        var hooks = new ImageIntakeHooks { StageCompleted = (stage, _) => stages.Add(stage) };

        // Act
        var result = await ImageUploadIntake.Process(upload, "image/png", new ScriptedScanner(MalwareScanResult.Rejected), IntakeOptions.Create(hooks), TestContext.Current.CancellationToken);

        // Assert
        result.Status.ShouldBe(ImageIntakeStatus.ScanRejected);
        result.Image.ShouldBeNull();
        stages.ShouldBe([ImageIntakeStage.Spool, ImageIntakeStage.Scan]);
    }

    [Fact]
    public async Task A_scanner_that_fails_makes_the_intake_unavailable_and_reports_the_exception()
    {
        // Arrange
        using var upload = new MemoryStream(UploadImages.Create(16, 16, MagickFormat.Png));
        var failure = new IOException("scanner down");
        Exception? reported = null;
        var hooks = new ImageIntakeHooks { ScannerFailed = exception => reported = exception };

        // Act
        var result = await ImageUploadIntake.Process(upload, "image/png", new ScriptedScanner(failure: failure), IntakeOptions.Create(hooks), TestContext.Current.CancellationToken);

        // Assert
        result.Status.ShouldBe(ImageIntakeStatus.ScannerUnavailable);
        reported.ShouldBeSameAs(failure);
    }

    [Fact]
    public async Task A_scanner_that_answers_failed_makes_the_intake_unavailable()
    {
        // Arrange
        using var upload = new MemoryStream(UploadImages.Create(16, 16, MagickFormat.Png));

        // Act
        var result = await ImageUploadIntake.Process(upload, "image/png", new ScriptedScanner(MalwareScanResult.Failed), IntakeOptions.Create(), TestContext.Current.CancellationToken);

        // Assert
        result.Status.ShouldBe(ImageIntakeStatus.ScannerUnavailable);
    }

    [Fact]
    public async Task Disabled_scanning_accepts_the_image_and_says_so()
    {
        // Arrange
        using var upload = new MemoryStream(UploadImages.Create(16, 16, MagickFormat.Png));

        // Act
        var result = await ImageUploadIntake.Process(upload, "image/png", new ScriptedScanner(MalwareScanResult.Disabled), IntakeOptions.Create(), TestContext.Current.CancellationToken);

        // Assert
        result.Image.ShouldNotBeNull().ScanVerdict.ShouldBe(UploadScanVerdict.Disabled);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("text/plain")]
    [InlineData("image/gif")]
    [InlineData("image/png, image/jpeg")]
    [InlineData("image/avif")]
    public async Task A_declared_type_that_is_not_allowed_is_refused_without_scanning(string? declared)
    {
        // Arrange
        using var upload = new MemoryStream(UploadImages.Create(16, 16, MagickFormat.Png));
        var scanner = new ScriptedScanner();

        // Act
        var result = await ImageUploadIntake.Process(upload, declared, scanner, IntakeOptions.Create(), TestContext.Current.CancellationToken);

        // Assert
        result.Status.ShouldBe(ImageIntakeStatus.UnsupportedDeclaredType);
        scanner.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task Parameters_of_the_declared_type_are_ignored()
    {
        // Arrange
        using var upload = new MemoryStream(UploadImages.Create(16, 16, MagickFormat.Png));

        // Act
        var result = await ImageUploadIntake.Process(upload, "Image/PNG; charset=binary", new ScriptedScanner(), IntakeOptions.Create(), TestContext.Current.CancellationToken);

        // Assert
        result.Status.ShouldBe(ImageIntakeStatus.Accepted);
    }

    [Fact]
    public async Task A_format_that_differs_from_the_declared_type_is_a_mismatch()
    {
        // Arrange
        using var upload = new MemoryStream(UploadImages.Create(16, 16, MagickFormat.Png));

        // Act
        var result = await ImageUploadIntake.Process(upload, "image/jpeg", new ScriptedScanner(), IntakeOptions.Create(), TestContext.Current.CancellationToken);

        // Assert
        result.Status.ShouldBe(ImageIntakeStatus.TypeMismatch);
    }

    [Fact]
    public async Task Bytes_that_are_not_an_image_are_refused_after_the_scan()
    {
        // Arrange
        using var upload = new MemoryStream("not an image at all"u8.ToArray());
        var scanner = new ScriptedScanner();

        // Act
        var result = await ImageUploadIntake.Process(upload, "image/png", scanner, IntakeOptions.Create(), TestContext.Current.CancellationToken);

        // Assert
        result.Status.ShouldBe(ImageIntakeStatus.NotAnImage);
        scanner.Calls.ShouldBe(1);
    }

    [Fact]
    public async Task An_empty_upload_is_an_invalid_length()
    {
        // Arrange
        using var upload = new MemoryStream();
        var scanner = new ScriptedScanner();

        // Act
        var result = await ImageUploadIntake.Process(upload, "image/png", scanner, IntakeOptions.Create(), TestContext.Current.CancellationToken);

        // Assert
        result.Status.ShouldBe(ImageIntakeStatus.InvalidLength);
        scanner.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task An_upload_over_the_size_limit_is_an_invalid_length_without_scanning()
    {
        // Arrange
        using var upload = new MemoryStream(UploadImages.Create(64, 64, MagickFormat.Png));
        var scanner = new ScriptedScanner();
        var options = IntakeOptions.Create() with { MaxBytes = 16 };

        // Act
        var result = await ImageUploadIntake.Process(upload, "image/png", scanner, options, TestContext.Current.CancellationToken);

        // Assert
        result.Status.ShouldBe(ImageIntakeStatus.InvalidLength);
        scanner.Calls.ShouldBe(0);
    }

    [Fact]
    public async Task An_image_wider_than_the_decode_limits_is_refused()
    {
        // Arrange
        using var upload = new MemoryStream(UploadImages.Create(64, 64, MagickFormat.Png));
        var options = IntakeOptions.Create() with { DecodeLimits = new ImageProcessingLimits(32, 32, 1024) };

        // Act
        var result = await ImageUploadIntake.Process(upload, "image/png", new ScriptedScanner(), options, TestContext.Current.CancellationToken);

        // Assert
        result.Status.ShouldBe(ImageIntakeStatus.DimensionsTooLarge);
    }

    [Fact]
    public async Task An_animated_image_is_refused_only_when_animation_is_rejected()
    {
        // Arrange
        var animated = UploadImages.CreateAnimatedWebP();
        using var rejectedUpload = new MemoryStream(animated);
        using var allowedUpload = new MemoryStream(animated);
        var rejecting = IntakeOptions.Create() with { RejectAnimation = true };

        // Act
        var rejected = await ImageUploadIntake.Process(rejectedUpload, "image/webp", new ScriptedScanner(), rejecting, TestContext.Current.CancellationToken);
        var allowed = await ImageUploadIntake.Process(allowedUpload, "image/webp", new ScriptedScanner(), IntakeOptions.Create(), TestContext.Current.CancellationToken);

        // Assert
        rejected.Status.ShouldBe(ImageIntakeStatus.Animated);
        allowed.Status.ShouldBe(ImageIntakeStatus.Accepted);
    }

    [Fact]
    public async Task A_stream_that_cannot_seek_is_spooled_and_accepted()
    {
        // Arrange
        await using var upload = new ForwardOnlyStream(UploadImages.Create(24, 24, MagickFormat.Png));
        var options = IntakeOptions.Create() with { SpoolMemoryThresholdBytes = 16 };

        // Act
        var result = await ImageUploadIntake.Process(upload, "image/png", new ScriptedScanner(), options, TestContext.Current.CancellationToken);

        // Assert
        result.Status.ShouldBe(ImageIntakeStatus.Accepted);
    }

    [Fact]
    public async Task Every_stage_reports_its_duration_in_order()
    {
        // Arrange
        using var upload = new MemoryStream(UploadImages.Create(16, 16, MagickFormat.Png));
        var stages = new List<ImageIntakeStage>();
        var hooks = new ImageIntakeHooks { StageCompleted = (stage, _) => stages.Add(stage) };

        // Act
        await ImageUploadIntake.Process(upload, "image/png", new ScriptedScanner(), IntakeOptions.Create(hooks), TestContext.Current.CancellationToken);

        // Assert
        stages.ShouldBe([ImageIntakeStage.Spool, ImageIntakeStage.Scan, ImageIntakeStage.Sanitize, ImageIntakeStage.Probe]);
    }

    [Fact]
    public async Task Cancellation_propagates_instead_of_becoming_a_status()
    {
        // Arrange
        using var upload = new MemoryStream(UploadImages.Create(16, 16, MagickFormat.Png));
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        // Act
        Func<Task> process = async () => await ImageUploadIntake.Process(upload, "image/png", new ScriptedScanner(), IntakeOptions.Create(), cancelled.Token);

        // Assert
        await process.ShouldThrowAssignableTo<OperationCanceledException>();
    }

    [Fact]
    public async Task Missing_arguments_are_refused()
    {
        // Arrange
        using var upload = new MemoryStream();
        var options = IntakeOptions.Create();
        var scanner = new ScriptedScanner();

        // Act
        Func<Task> noContent = async () => await ImageUploadIntake.Process(null!, "image/png", scanner, options, TestContext.Current.CancellationToken);
        Func<Task> noScanner = async () => await ImageUploadIntake.Process(upload, "image/png", null!, options, TestContext.Current.CancellationToken);
        Func<Task> noOptions = async () => await ImageUploadIntake.Process(upload, "image/png", scanner, null!, TestContext.Current.CancellationToken);

        // Assert
        await noContent.ShouldThrow<ArgumentNullException>();
        await noScanner.ShouldThrow<ArgumentNullException>();
        await noOptions.ShouldThrow<ArgumentNullException>();
    }
}
