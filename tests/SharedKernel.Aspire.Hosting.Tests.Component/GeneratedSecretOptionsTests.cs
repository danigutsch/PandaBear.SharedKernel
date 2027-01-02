using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;

namespace SharedKernel.Aspire.Hosting.Tests.Component;

/// <summary>Tests the options of AddGeneratedSecret: random bytes as Base64, and a value that is kept exactly when the AppHost keeps its state.</summary>
public sealed class GeneratedSecretOptionsTests
{
    private const string PersistentRun = "--AppHost:Persistence=Persistent";
    private const string EphemeralRun = "--AppHost:Persistence=Ephemeral";

    [Theory]
    [InlineData(16)]
    [InlineData(32)]
    [InlineData(64)]
    public async Task Random_bytes_are_standard_base64_of_the_requested_count(int byteCount)
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);

        // Act
        var secret = builder.AddGeneratedSecret("encryption-key", key => key.RandomByteCount = byteCount);
        var value = await secret.Resource.GetValueAsync(TestContext.Current.CancellationToken);

        // Assert
        secret.Resource.Secret.ShouldBeTrue("the dashboard must mask it and a publish must treat it as a secret");
        Convert.FromBase64String(value.ShouldNotBeNull()).Length.ShouldBe(byteCount);
    }

    [Fact]
    public async Task Two_secrets_get_different_random_bytes()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);

        // Act
        var first = await builder.AddGeneratedSecret("first-key", static key => key.RandomByteCount = 32).Resource.GetValueAsync(TestContext.Current.CancellationToken);
        var second = await builder.AddGeneratedSecret("second-key", static key => key.RandomByteCount = 32).Resource.GetValueAsync(TestContext.Current.CancellationToken);

        // Assert
        first.ShouldNotBe(second);
    }

    [Fact]
    public async Task Random_bytes_are_generated_once_for_one_parameter()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);
        var secret = builder.AddGeneratedSecret("encryption-key", static key => key.RandomByteCount = 32);

        // Act
        var first = await secret.Resource.GetValueAsync(TestContext.Current.CancellationToken);
        var second = await secret.Resource.GetValueAsync(TestContext.Current.CancellationToken);

        // Assert
        second.ShouldBe(first, "every resource that receives the parameter must get the same key");
    }

    [Fact]
    public async Task Without_a_byte_count_the_value_is_letters_and_digits_of_the_minimum_length()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);

        // Act
        var secret = builder.AddGeneratedSecret("api-key", static key => key.MinLength = 40);
        var value = await secret.Resource.GetValueAsync(TestContext.Current.CancellationToken);

        // Assert
        secret.Resource.Secret.ShouldBeTrue();
        value.ShouldNotBeNull().Length.ShouldBeGreaterThanOrEqualTo(40);
        value.ShouldAllSatisfy(character => char.IsAsciiLetterOrDigit(character).ShouldBeTrue());
    }

    [Fact]
    public async Task A_configured_value_wins_over_generated_random_bytes()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);
        builder.Configuration["Parameters:encryption-key"] = "saved-in-user-secrets";

        // Act
        var secret = builder.AddGeneratedSecret("encryption-key", static key => key.RandomByteCount = 32);
        var value = await secret.Resource.GetValueAsync(TestContext.Current.CancellationToken);

        // Assert
        value.ShouldBe("saved-in-user-secrets");
    }

    [Theory]
    [InlineData(PersistentRun, null, true)]
    [InlineData(PersistentRun, 32, true)]
    [InlineData(EphemeralRun, null, false)]
    [InlineData(EphemeralRun, 32, false)]
    public void The_value_is_saved_exactly_when_the_app_host_keeps_its_state(string mode, int? byteCount, bool expected)
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([mode]);

        // Act
        var secret = builder.AddGeneratedSecret("encryption-key", key => key.RandomByteCount = byteCount);

        // Assert
        secret.Resource.IsSavedToUserSecrets().ShouldBe(expected);
    }

    [Theory]
    [InlineData(PersistentRun, false)]
    [InlineData(EphemeralRun, true)]
    public void An_explicit_choice_wins_over_the_state_of_the_app_host(string mode, bool persist)
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([mode]);

        // Act
        var secret = builder.AddGeneratedSecret("encryption-key", key => key.Persist = persist);

        // Assert
        secret.Resource.IsSavedToUserSecrets().ShouldBe(persist);
    }

    [Fact]
    public void An_explicit_choice_does_not_read_the_persistence_setting()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder(["--AppHost:Persistence=maybe"]);

        // Act
        var secret = builder.AddGeneratedSecret("encryption-key", static key => key.Persist = false);

        // Assert
        secret.Resource.IsSavedToUserSecrets().ShouldBeFalse();
    }

    [Fact]
    public void An_unknown_persistence_setting_is_refused_when_the_secret_follows_it()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder(["--AppHost:Persistence=maybe"]);

        // Act
        Action add = () => builder.AddGeneratedSecret("encryption-key", static key => key.RandomByteCount = 32);

        // Assert
        add.ShouldThrow<InvalidOperationException>().Message.ShouldContain("AppHost:Persistence", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(PersistentRun)]
    [InlineData(EphemeralRun)]
    public void The_overload_without_options_never_saves_the_value(string mode)
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([mode]);

        // Act
        var secret = builder.AddGeneratedSecret("api-key");

        // Assert
        secret.Resource.IsSavedToUserSecrets().ShouldBeFalse("callers of this overload keep a fresh value in every run");
        secret.Resource.Default.ShouldBeOfType<GenerateParameterDefault>().MinLength.ShouldBe(32);
    }

    [Fact]
    public void A_publish_asks_the_deployment_for_random_bytes_instead_of_describing_a_generated_password()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder(["--operation", "publish"]);

        // Act
        var secret = builder.AddGeneratedSecret("encryption-key", static key => key.RandomByteCount = 32);

        // Assert
        secret.Resource.Secret.ShouldBeTrue();
        secret.Resource.Default.ShouldBeNull("a manifest can only describe a generated password, which is no Base64 key");
    }

    [Fact]
    public void A_publish_describes_a_generated_password_of_letters_and_digits()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder(["--operation", "publish"]);

        // Act
        var secret = builder.AddGeneratedSecret("api-key", static key => key.MinLength = 48);

        // Assert
        var generated = secret.Resource.Default.ShouldBeOfType<GenerateParameterDefault>();
        generated.MinLength.ShouldBe(48);
        generated.Special.ShouldBeFalse();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(15)]
    public void A_minimum_length_below_sixteen_is_refused(int minLength)
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);

        // Act
        Action add = () => builder.AddGeneratedSecret("api-key", key => key.MinLength = minLength);

        // Assert
        add.ShouldThrow<ArgumentOutOfRangeException>().ParamName.ShouldBe("MinLength");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(15)]
    public void Fewer_than_sixteen_random_bytes_are_refused(int byteCount)
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);

        // Act
        Action add = () => builder.AddGeneratedSecret("encryption-key", key => key.RandomByteCount = byteCount);

        // Assert
        add.ShouldThrow<ArgumentOutOfRangeException>().ParamName.ShouldBe("RandomByteCount");
    }

    [Fact]
    public void Missing_arguments_are_refused()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);

        var blank = new string(' ', 1);

        // Act
        Action withoutBuilder = () => GeneratedSecretExtensions.AddGeneratedSecret(null!, "api-key", static _ => { });
        Action withoutName = () => builder.AddGeneratedSecret(blank, static _ => { });
        Action withoutOptions = () => builder.AddGeneratedSecret("api-key", null!);

        // Assert
        withoutBuilder.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("builder");
        withoutName.ShouldThrow<ArgumentException>().ParamName.ShouldBe("name");
        withoutOptions.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("configure");
    }

    [Theory]
    [InlineData(PersistentRun, true)]
    [InlineData(EphemeralRun, false)]
    public void A_postgresql_password_from_a_generated_secret_is_kept_with_the_data_volume(string mode, bool expected)
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([mode]);
        var password = builder.AddGeneratedSecret("postgres-password", static _ => { });

        // Act
        var postgres = builder.AddPostgres("postgres", password: password)
            .WithPersistentState(static state => state.WithDataVolume());

        // Assert
        postgres.Resource.PasswordParameter.ShouldBeSameAs(password.Resource);
        postgres.Resource.PasswordParameter.IsSavedToUserSecrets().ShouldBe(expected);
        postgres.Resource.Annotations.OfType<ContainerMountAnnotation>().Count().ShouldBe(expected ? 1 : 0);
    }

    [Theory]
    [InlineData(PersistentRun)]
    [InlineData(EphemeralRun)]
    public void The_password_that_the_postgresql_integration_generates_is_saved_in_every_local_run(string mode)
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([mode]);

        // Act
        var postgres = builder.AddPostgres("postgres");

        // Assert
        postgres.Resource.PasswordParameter.IsSavedToUserSecrets().ShouldBeTrue("a kept data volume must still open in the next run without a helper of this package");
    }
}
