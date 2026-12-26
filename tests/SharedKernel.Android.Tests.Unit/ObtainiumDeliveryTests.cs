using System.Text;

namespace SharedKernel.Android.Tests.Unit;

/// <summary>Tests the two ways to bring apps to Obtainium. The scripts run in a real shell.</summary>
[Trait(TestTraitNames.CapabilityName, "ObtainiumDelivery")]
public sealed class ObtainiumDeliveryTests : IDisposable
{
    private readonly DeliveryScenario _scenario = new();

    [LinuxFact]
    public async Task A_copied_import_is_current()
    {
        // Arrange
        var delivery = await _scenario.Delivery();
        var before = await delivery.IsImportCurrent(DeliveryScenario.Import, TestContext.Current.CancellationToken);

        // Act
        await delivery.CopyImport(DeliveryScenario.Import, TestContext.Current.CancellationToken);

        // Assert
        before.ShouldBeFalse();
        var content = await File.ReadAllBytesAsync(_scenario.Phone.Settings.ImportFile, TestContext.Current.CancellationToken);
        content.ShouldBe(DeliveryScenario.Import);
        Directory.GetFileSystemEntries(Path.GetDirectoryName(_scenario.Phone.Settings.ImportFile)!).ShouldHaveSingleItem();
    }

    [LinuxFact]
    public async Task Paths_and_digests_reach_the_phone_on_standard_input_only()
    {
        // Arrange
        var delivery = await _scenario.Delivery();

        // Act
        await delivery.CopyImport(DeliveryScenario.Import, TestContext.Current.CancellationToken);
        await _scenario.Open(delivery, TimeSpan.FromMinutes(1));

        // Assert
        _scenario.Phone.Calls.ShouldNotContain(call => call.Any(argument =>
            argument.Contains(_scenario.Phone.Settings.ImportFile, StringComparison.Ordinal)
            || argument.Contains(_scenario.Phone.Settings.MirrorDirectory, StringComparison.Ordinal)
            || argument.Contains(_scenario.Phone.Settings.Package, StringComparison.Ordinal)
            || argument.Contains("obtainium://", StringComparison.Ordinal)));
    }

    [LinuxFact]
    public async Task A_symbolic_link_as_target_is_refused()
    {
        // Arrange
        var delivery = await _scenario.Delivery();
        var victim = Path.Combine(Path.GetDirectoryName(_scenario.Phone.Settings.ImportFile)!, "victim");
        await File.WriteAllTextAsync(victim, "keep", TestContext.Current.CancellationToken);
        File.CreateSymbolicLink(_scenario.Phone.Settings.ImportFile, victim);

        // Act
        Func<Task> act = async () => await delivery.CopyImport(DeliveryScenario.Import, TestContext.Current.CancellationToken);
        _ = await act.ShouldThrow<IOException>();

        // Assert
        var kept = await File.ReadAllTextAsync(victim, TestContext.Current.CancellationToken);
        kept.ShouldBe("keep");
    }

    [LinuxFact]
    public async Task A_staged_copy_with_another_digest_does_not_replace_the_file()
    {
        // Arrange
        var delivery = await _scenario.Delivery();
        var target = _scenario.Phone.Settings.ImportFile;
        await File.WriteAllTextAsync(target, "keep", TestContext.Current.CancellationToken);
        _scenario.Phone.StandIns = "sha256sum() { cat > /dev/null; echo '0000  -'; }";

        // Act
        Func<Task> act = async () => await delivery.CopyImport(DeliveryScenario.Import, TestContext.Current.CancellationToken);
        _ = await act.ShouldThrow<IOException>();

        // Assert
        var kept = await File.ReadAllTextAsync(target, TestContext.Current.CancellationToken);
        kept.ShouldBe("keep");
        Directory.GetFileSystemEntries(Path.GetDirectoryName(target)!).ShouldHaveSingleItem();
    }

    [LinuxFact]
    public async Task An_answer_without_a_digest_is_refused()
    {
        // Arrange
        var delivery = await _scenario.Delivery();
        _scenario.Phone.Rewrite = static (_, _) => new CapturedProcessOutput(0, "warning"u8.ToArray(), string.Empty);

        // Act
        Func<Task> act = async () => await delivery.IsImportCurrent(DeliveryScenario.Import, TestContext.Current.CancellationToken);
        var exception = await act.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldNotContain("warning", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task A_file_that_differs_after_the_copy_is_reported()
    {
        // Arrange
        var delivery = await _scenario.Delivery();
        _scenario.Phone.Rewrite = static (script, output) => script.Contains("echo missing", StringComparison.Ordinal) ? new CapturedProcessOutput(0, "missing\n"u8.ToArray(), string.Empty) : output;

        // Act
        Func<Task> act = async () => await delivery.CopyImport(DeliveryScenario.Import, TestContext.Current.CancellationToken);
        var exception = await act.ShouldThrow<IOException>();

        // Assert
        exception.Message.ShouldContain("differs", StringComparison.Ordinal);
    }

    [LinuxFact]
    public async Task Links_open_one_after_another_until_the_phone_shows_them()
    {
        // Arrange
        var delivery = await _scenario.Delivery();

        // Act
        await _scenario.Open(delivery, TimeSpan.FromMinutes(1));
        var pending = await delivery.CountPendingLinks(DeliveryScenario.Links, TestContext.Current.CancellationToken);

        // Assert
        _scenario.Phone.Links.ShouldBe([DeliveryScenario.Discovery, DeliveryScenario.Batch]);
        _scenario.Output.ToString().ShouldBe("Confirm link 1 of 2 on the phone.\nConfirm link 2 of 2 on the phone.\n");
        pending.ShouldBe(0);
    }

    [LinuxFact]
    public async Task A_link_that_the_phone_already_shows_is_skipped()
    {
        // Arrange
        var delivery = await _scenario.Delivery();
        _scenario.Phone.Track("org.example.first", DeliveryScenario.OnPhone);

        // Act
        var pending = await delivery.CountPendingLinks(DeliveryScenario.Links, TestContext.Current.CancellationToken);
        await _scenario.Open(delivery, TimeSpan.FromMinutes(1));

        // Assert
        pending.ShouldBe(1);
        _scenario.Phone.Links.ShouldHaveSingleItem().ShouldBe(DeliveryScenario.Discovery);
    }

    [LinuxTheory]
    [InlineData("""{"id":"org.example.first","name":"Other","additionalSettings":"{\"trackOnly\":false}"}""")]
    [InlineData("""{"id":"org.example.first","name":"First","additionalSettings":"{\"trackOnly\":true}"}""")]
    [InlineData("""{"id":"org.example.first","additionalSettings":""}""")]
    public async Task An_app_with_another_value_is_still_pending(string record)
    {
        // Arrange
        var delivery = await _scenario.Delivery();
        _scenario.Phone.Track("org.example.first", record);

        // Act
        var pending = await delivery.CountPendingLinks(DeliveryScenario.Links, TestContext.Current.CancellationToken);

        // Assert
        pending.ShouldBe(2);
    }

    [LinuxFact]
    public async Task A_link_without_confirmation_stops_the_delivery()
    {
        // Arrange
        var delivery = await _scenario.Delivery();

        // Act
        Func<Task> act = async () => await delivery.OpenLinks(DeliveryScenario.Links, TimeSpan.FromMilliseconds(50), _scenario.Output, TestContext.Current.CancellationToken);
        var exception = await act.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("Stopped at link 1 of 2", StringComparison.Ordinal);
        exception.Message.ShouldNotContain("example", StringComparison.Ordinal);
        _scenario.Phone.Links.ShouldHaveSingleItem();
    }

    [LinuxFact]
    public async Task A_phone_that_cannot_open_the_link_stops_the_delivery()
    {
        // Arrange
        var delivery = await _scenario.Delivery();
        _scenario.Phone.OpenStatus = "timeout";

        // Act
        Func<Task> act = async () => await _scenario.Open(delivery, TimeSpan.FromMinutes(1));
        var exception = await act.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("did not open Obtainium", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"links":["https://example.invalid/"]}""")]
    [InlineData("""{"links":[3]}""")]
    [InlineData("""{"links":["obtainium://apps/%5B3%5D"]}""")]
    [InlineData("""{"links":["obtainium://add/https%3A%2F%2Fexample.invalid\nsecond"]}""")]
    [InlineData("""{"links":["obtainium://add/file%3A%2F%2F%2Fa"]}""")]
    public void A_file_with_another_content_is_not_a_link_file(string content)
    {
        // Act, Assert
        Func<object?> act = () => ObtainiumDelivery.CountLinks(Encoding.UTF8.GetBytes(content));
        act.ShouldThrow<InvalidOperationException>();
    }

    /// <inheritdoc />
    public void Dispose() => _scenario.Dispose();
}
