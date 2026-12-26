using System.Net;
using System.Runtime.Versioning;
using System.Security.Cryptography.X509Certificates;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests what <see cref="WslHealthCheck"/> reports, and how <see cref="WslHealthNotifier"/> protects its secret.</summary>
[Trait(TestTraitNames.CapabilityName, "Wsl")]
[SupportedOSPlatform("linux")]
public sealed class WslHealthTests
{
    private const string Address = "https://notify.example.invalid/topic";

    [LinuxFact]
    public async Task A_distribution_that_meets_every_condition_has_no_problem()
    {
        // Arrange
        using SystemScenario system = new();
        WslHealthCheck check = new(new WslDeclaration(health: new WslHealthDeclaration(8, 15_000_000, 17_000_000)), system.Observer) { SystemRoot = system.Root };

        // Act
        var problems = await check.Run(TestContext.Current.CancellationToken);

        // Assert
        problems.ShouldBeEmpty();
    }

    [LinuxFact]
    public async Task Every_condition_is_reported_also_after_the_first_one()
    {
        // Arrange
        using SystemScenario system = new();
        WslDeclaration declaration = new(journal: new Dictionary<string, string> { ["SystemMaxUse"] = "1G" }, health: new WslHealthDeclaration(4, 1, 2));
        WslHealthCheck check = new(declaration, system.Observer) { SystemRoot = system.Root };

        // Act
        var problems = await check.Run(TestContext.Current.CancellationToken);

        // Assert
        problems.ShouldBe(
        [
            "The distribution has 8 processors, and 4 are declared.",
            "The distribution has 16000000 KiB of memory, which is outside the declared range.",
            "These limits of the journal differ from the declaration: SystemMaxUse.",
        ]);
    }

    [LinuxFact]
    public async Task A_condition_that_cannot_be_observed_is_a_problem_and_its_output_is_not_quoted()
    {
        // Arrange
        using SystemScenario system = new() { Processors = "example-output" };
        system.Write("proc/meminfo", "MemTotal: many kB\n");
        WslHealthCheck check = new(new WslDeclaration(health: new WslHealthDeclaration(4, 1)), system.Observer) { SystemRoot = system.Root };

        // Act
        var problems = await check.Run(TestContext.Current.CancellationToken);

        // Assert
        problems.ShouldBe(["The number of processors could not be observed.", "The memory could not be observed."]);
    }

    [LinuxFact]
    public async Task Memory_without_a_total_could_not_be_observed()
    {
        // Arrange
        using SystemScenario system = new();
        system.Write("proc/meminfo", "MemFree: 1 kB\n");
        WslHealthCheck check = new(new WslDeclaration(health: new WslHealthDeclaration(maxMemoryKiB: 1)), system.Observer) { SystemRoot = system.Root };

        // Act
        var problems = await check.Run(TestContext.Current.CancellationToken);

        // Assert
        problems.ShouldBe(["The memory could not be observed."]);
    }

    [Theory]
    [InlineData(null, "Bearer example-secret")]
    [InlineData("example", "Basic ZXhhbXBsZTpleGFtcGxlLXNlY3JldA==")]
    public async Task The_problems_are_sent_as_text_with_the_secret_in_the_header(string? user, string authorization)
    {
        // Arrange
        using FakeNotifyServer server = new(static _ => new HttpResponseMessage(HttpStatusCode.OK));
        WslHealthNotifier notifier = new(new WslHealthDeclaration(4, notifyAddress: Address, notifyUser: user), "example-secret\r\n", server);

        // Act
        await notifier.Send(["First.", "Second."], TestContext.Current.CancellationToken);

        // Assert
        server.Requests.ShouldBe([$"POST {Address} {authorization} text/plain First.\nSecond."]);
    }

    [Theory]
    [InlineData("refused", "The notification was refused with status 302.")]
    [InlineData("unreachable", "The notification could not be sent (NameResolutionError).")]
    [InlineData("slow", "The notification was not accepted within 15 seconds.")]
    public async Task A_failure_names_neither_the_address_nor_the_secret_nor_the_answer(string kind, string message)
    {
        // Arrange
        using FakeNotifyServer server = new(_ => kind switch
        {
            "refused" => new HttpResponseMessage(HttpStatusCode.Redirect) { Content = new StringContent("example-answer") },
            "slow" => throw new TaskCanceledException(),
            _ => throw new HttpRequestException(HttpRequestError.NameResolutionError, Address),
        });
        WslHealthNotifier notifier = new(new WslHealthDeclaration(4, notifyAddress: Address), "example-secret", server);
        Func<Task> send = async () => await notifier.Send(["First."], TestContext.Current.CancellationToken);

        // Act
        var exception = await send.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe(message);
        exception.InnerException.ShouldBeNull();
    }

    [Theory]
    [InlineData("")]
    [InlineData("\n")]
    [InlineData("two words")]
    [InlineData("secr\u00e9t")]
    [InlineData("secret\nX-Other: 1")]
    public void A_secret_that_is_not_one_visible_word_is_refused_without_quoting_it(string secret)
    {
        // Arrange
        Action create = () => _ = new WslHealthNotifier(new WslHealthDeclaration(4, notifyAddress: Address), secret);

        // Act
        var exception = create.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe("The secret of the notification must have 1 to 1024 visible ASCII characters without spaces.");
    }

    [Fact]
    public async Task Nothing_is_sent_without_a_problem()
    {
        // Arrange
        WslHealthNotifier notifier = new(new WslHealthDeclaration(4, notifyAddress: Address), "example-secret");
        Func<Task> send = async () => await notifier.Send([], TestContext.Current.CancellationToken);

        // Act
        var exception = await send.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith("There must be a problem to send.", StringComparison.Ordinal);
    }

    [Fact]
    public void The_default_handler_follows_no_redirect_and_checks_for_a_revocation()
    {
        // Act
        using var handler = WslHealthNotifier.CreateHandler();

        // Assert
        handler.AllowAutoRedirect.ShouldBeFalse();
        handler.UseCookies.ShouldBeFalse();
        handler.SslOptions.CertificateRevocationCheckMode.ShouldBe(X509RevocationMode.Online);
    }

    [Theory]
    [InlineData("http://notify.example.invalid/topic")]
    [InlineData("https://user@notify.example.invalid/topic")]
    [InlineData("https://notify.example.invalid/topic?token=a")]
    [InlineData("https://notify.example.invalid/topic#a")]
    [InlineData("https://notify.example.invalid/ topic")]
    [InlineData("https:\\\\notify.example.invalid")]
    [InlineData("notify.example.invalid")]
    public void An_address_that_is_not_plain_https_is_refused(string address)
    {
        // Arrange
        Action create = () => _ = new WslHealthNotifier(new WslHealthDeclaration(4, notifyAddress: address), "example-secret");

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith("notifyAddress must be an https address", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("localhost")]
    [InlineData("LOCALHOST.")]
    [InlineData("notify.localhost")]
    [InlineData("127.0.0.1")]
    [InlineData("127.1")]
    [InlineData("2130706433")]
    [InlineData("0.0.0.0")]
    [InlineData("10.0.0.1")]
    [InlineData("172.16.0.1")]
    [InlineData("172.31.255.1")]
    [InlineData("192.168.0.1")]
    [InlineData("169.254.169.254")]
    [InlineData("[::]")]
    [InlineData("[::1]")]
    [InlineData("[::ffff:10.0.0.1]")]
    [InlineData("[fe80::1]")]
    [InlineData("[fd00::1]")]
    [InlineData("[fec0::1]")]
    [InlineData("[::10.0.0.1]")]
    [InlineData("[64:ff9b::a00:1]")]
    [InlineData("[64:ff9b:1::1]")]
    [InlineData("[2002:a00:1::1]")]
    [InlineData("notify")]
    [InlineData("notify.")]
    [InlineData("notify.internal")]
    [InlineData("NOTIFY.Local")]
    [InlineData("notify.local.")]
    [InlineData("home.arpa")]
    [InlineData("notify.home.arpa")]
    public void An_address_of_this_host_or_a_private_network_is_refused(string host)
    {
        // Arrange
        Action create = () => _ = new WslHealthNotifier(new WslHealthDeclaration(4, notifyAddress: $"https://{host}/topic"), "example-secret");

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith("notifyAddress must not name this host, a local name, or an address of a private, link-local, loopback, or translated range.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("192.0.2.1")]
    [InlineData("172.32.0.1")]
    [InlineData("[2001:db8::1]")]
    [InlineData("localhost.example.invalid")]
    [InlineData("internal.example.invalid")]
    [InlineData("notify.notlocal")]
    [InlineData("[2001:db8:64:ff9b::1]")]
    public void A_public_address_is_accepted(string host)
    {
        // Arrange
        WslHealthDeclaration declaration = new(4, notifyAddress: $"https://{host}/topic");

        // Act
        WslHealthNotifier notifier = new(declaration, "example-secret");

        // Assert
        notifier.ShouldNotBeNull();
    }

    [Theory]
    [InlineData(0, null, null, null, "health.processors must be positive.")]
    [InlineData(null, 0L, null, null, "health.minMemoryKiB must be positive.")]
    [InlineData(null, 2L, 1L, null, "health.maxMemoryKiB must be positive and at least minMemoryKiB.")]
    [InlineData(1, null, null, "example", "health.notifyUser needs notifyAddress.")]
    [InlineData(null, null, null, null, "health must have a condition, or journal a limit.")]
    public void An_invalid_condition_is_refused(int? processors, long? minimum, long? maximum, string? user, string message)
    {
        // Arrange
        WslDeclaration declaration = new(health: new WslHealthDeclaration(processors, minimum, maximum, notifyUser: user));
        Action create = () => _ = new WslHealthCheck(declaration, ScriptedProcessRunner.InOrder());

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith(message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("a:b", "notifyUser must have only")]
    public void A_user_whose_name_would_end_early_is_refused(string user, string message)
    {
        // Arrange
        Action create = () => _ = new WslHealthNotifier(new WslHealthDeclaration(4, notifyAddress: Address, notifyUser: user), "example-secret");

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith(message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_notifier_without_an_address_is_refused()
    {
        // Arrange
        Action create = static () => _ = new WslHealthNotifier(new WslHealthDeclaration(4), "example-secret");

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith("notifyAddress is missing.", StringComparison.Ordinal);
    }
}
