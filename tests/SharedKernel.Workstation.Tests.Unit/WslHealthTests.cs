using System.Net;
using System.Runtime.Versioning;
using System.Security.Cryptography.X509Certificates;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests what <see cref="WslHealthCheck"/> reports, and how <see cref="HttpNotifier"/> protects its secret.</summary>
[Trait(TestTraitNames.CapabilityName, "Wsl")]
[SupportedOSPlatform("linux")]
public sealed class WslHealthTests
{
    private const string Address = TrialRecipient.Address;
    private const string Token = """{ "token": "example-secret" }""";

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
    [InlineData(Address, null, Token, "Bearer example-secret")]
    [InlineData(Address, "example", """{ "password": "example-secret" }""", "Basic ZXhhbXBsZTpleGFtcGxlLXNlY3JldA==")]
    [InlineData(null, null, $$"""{ "address": "{{Address}}", "user": "example", "password": "example-secret" }""", "Basic ZXhhbXBsZTpleGFtcGxlLXNlY3JldA==")]
    [InlineData("https://other.example.invalid", "other", $$"""{ "address": "{{Address}}", "user": "example", "password": "example-secret" }""", "Basic ZXhhbXBsZTpleGFtcGxlLXNlY3JldA==")]
    [InlineData(null, null, $$"""{ "address": "{{Address}}", "token": "example-secret" }""", "Bearer example-secret")]
    public async Task The_problems_are_sent_as_text_with_the_secret_in_the_header(string? address, string? user, string document, string authorization)
    {
        // Arrange
        using FakeNotifyServer server = new(static _ => new HttpResponseMessage(HttpStatusCode.OK));
        HttpNotifier notifier = new(TrialRecipient.Parse(document, address, user), server);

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
        HttpNotifier notifier = new(TrialRecipient.Parse(Token), server);
        Func<Task> send = async () => await notifier.Send(["First."], TestContext.Current.CancellationToken);

        // Act
        var exception = await send.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe(message);
        exception.InnerException.ShouldBeNull();
    }

    [Theory]
    [InlineData("""{ "token": "" }""", "must have a secret of 1 to 1024 visible ASCII characters without spaces.")]
    [InlineData("""{ "token": "two words" }""", "must have a secret of 1 to 1024 visible ASCII characters without spaces.")]
    [InlineData("""{ "token": "secr\u00e9t" }""", "must have a secret of 1 to 1024 visible ASCII characters without spaces.")]
    [InlineData("""{ "user": "example", "password": "secret\nX-Other: 1" }""", "must have a secret of 1 to 1024 visible ASCII characters without spaces.")]
    [InlineData("{ }", "must have either a password or a token.")]
    [InlineData("""{ "user": "example", "password": "a", "token": "b" }""", "must have either a password or a token.")]
    [InlineData("""{ "password": "hidden" }""", "has a password and needs a user.")]
    [InlineData("""{ "user": "example", "token": "hidden" }""", "has a token, so neither it nor the settings may name a user.")]
    [InlineData("""{ "user": "a:b", "password": "hidden" }""", "has a user that must have only ASCII letters, digits, ., _, -, and @, and not start with -.")]
    [InlineData("null", "must be an object.")]
    [InlineData("hidden", "is not valid JSON of its format. See line 1.")]
    [InlineData("""{ "hidden": "hidden" }""", "is not valid JSON of its format. See line 1.")]
    [InlineData("""{ "token": "a", "token": "b" }""", "is not valid JSON of its format. See line 1.")]
    public void A_document_without_one_usable_secret_is_refused_without_quoting_it(string document, string problem)
    {
        // Arrange
        Action create = () => _ = TrialRecipient.Parse(document);

        // Act
        var exception = create.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe($"The document of the notification {problem}");
    }

    [Fact]
    public void A_secret_that_is_too_long_is_refused()
    {
        // Arrange
        Action create = static () => _ = TrialRecipient.Parse($$"""{ "token": "{{new string('a', 1025)}}" }""");

        // Act
        var exception = create.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldContain("1 to 1024", StringComparison.Ordinal);
    }

    [Fact]
    public void Without_any_address_the_document_is_refused()
    {
        // Arrange
        Action create = static () => _ = TrialRecipient.Parse(Token, address: null);

        // Act
        var exception = create.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe("The document of the notification needs an address, because the settings have no wsl.health.notifyAddress.");
    }

    [Fact]
    public async Task Nothing_is_sent_without_a_problem()
    {
        // Arrange
        HttpNotifier notifier = new(TrialRecipient.Parse(Token));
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
        using var handler = HttpNotifier.CreateHandler();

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
        Action declared = () => _ = TrialRecipient.Parse(Token, address);
        Action piped = () => _ = TrialRecipient.Parse(TrialRecipient.WithAddress(address), address: null);

        // Act
        var settings = declared.ShouldThrow<ArgumentException>();
        var document = piped.ShouldThrow<InvalidOperationException>();

        // Assert
        settings.Message.ShouldStartWith("notifyAddress must be an https address", StringComparison.Ordinal);
        document.Message.ShouldBe(
            "The document of the notification has an address that must be an https address of at most 2048 characters without user information, query, fragment, and spaces.");
    }

    [Fact]
    public void A_declared_user_that_is_no_name_is_refused()
    {
        // Arrange
        Action declared = static () => _ = TrialRecipient.Parse(Token, user: "example user");

        // Act
        var exception = declared.ShouldThrow<ArgumentException>();

        // Assert
        exception.ParamName.ShouldBe("user");
        exception.Message.ShouldStartWith("notifyUser must have only", StringComparison.Ordinal);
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
        const string rule = "must not name this host, a local name, or an address of a private, link-local, loopback, or translated range.";
        Action declared = () => _ = TrialRecipient.Parse(Token, $"https://{host}/topic");
        Action piped = () => _ = TrialRecipient.Parse(TrialRecipient.WithAddress($"https://{host}/topic"), address: null);

        // Act
        var settings = declared.ShouldThrow<ArgumentException>();
        var document = piped.ShouldThrow<InvalidOperationException>();

        // Assert
        settings.Message.ShouldStartWith($"notifyAddress {rule}", StringComparison.Ordinal);
        document.Message.ShouldBe($"The document of the notification has an address that {rule}");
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
        // Act
        var recipient = TrialRecipient.Parse(TrialRecipient.WithAddress($"https://{host}/topic"), address: null);

        // Assert
        recipient.ShouldNotBeNull();
    }

    [Theory]
    [InlineData(0, null, null, null, "health.processors must be positive.")]
    [InlineData(null, 0L, null, null, "health.minMemoryKiB must be positive.")]
    [InlineData(null, 2L, 1L, null, "health.maxMemoryKiB must be positive and at least minMemoryKiB.")]
    [InlineData(1, null, null, "a:b", "health.notifyUser must have only")]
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
}
