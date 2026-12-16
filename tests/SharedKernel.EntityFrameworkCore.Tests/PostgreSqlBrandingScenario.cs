using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using SharedKernel.Branding;
using SharedKernel.Branding.EntityFrameworkCore;
using SharedKernel.Branding.EntityFrameworkCore.Projection;
using SharedKernel.EntityFrameworkCore.Npgsql;
using SharedKernel.Messaging.IntegrationEvents.EntityFrameworkCore;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>PostgreSQL-backed host with the Branding source store, outbox and projection store on one context.</summary>
internal sealed class PostgreSqlBrandingScenario : IAsyncDisposable
{
    /// <summary>Lost race rule fixture value.</summary>
    public const string LostRaceRule = "test.lost-race";
    /// <summary>Fonts fixture value.</summary>
    public static readonly string[] Fonts = ["Georgia", "system-ui"];

    private readonly PostgreSqlTestDatabaseLease database;
    private readonly NpgsqlDataSource dataSource;
    private readonly ServiceProvider provider;

    private PostgreSqlBrandingScenario(PostgreSqlTestDatabaseLease database, NpgsqlDataSource dataSource, ServiceProvider provider)
    {
        this.database = database;
        this.dataSource = dataSource;
        this.provider = provider;
    }

    /// <summary>Default settings for the tests.</summary>
    public static BrandingSettingsDto DefaultSettings() => new()
    {
        BrandName = "Default",
        PrimaryColor = "#112233",
        AccentColor = "#445566",
        BackgroundColor = "#FFFFFF",
        TextColor = "#000000",
        HeadingFontFamily = "Georgia",
        BodyFontFamily = "system-ui",
    };

    /// <summary>Create for the tests.</summary>
    public static async ValueTask<PostgreSqlBrandingScenario> Create(PostgreSqlFixture fixture, CancellationToken ct, TimeProvider? timeProvider = null)
    {
        var database = await fixture.CreateIsolatedDatabase(ct);
        NpgsqlDataSource? dataSource = null;
        ServiceProvider? provider = null;
        try
        {
            dataSource = database.CreateDataSource(nameof(PostgreSqlBrandingScenario));
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSingleton(timeProvider ?? TimeProvider.System);
            services.AddBrandingStore<BrandingTestDbContext>(StoreOptions());
            services.AddBrandingProjectionStore<BrandingTestDbContext>(new BrandingProjectionStorageOptions
            {
                LostRaceRule = LostRaceRule,
                SaveChanges = static async (context, token) => await context.SaveChangesTranslatingUniqueViolations(new NpgsqlConstraintViolationParser(), token),
            });
            services.AddIntegrationEvents<BrandingTestDbContext>()
                .WithStorage(options =>
                {
                    options.Schema = "messaging";
                    options.OutboxSchema = "branding";
                    options.TransportSchema = "messaging";
                })
                .WithOutbox()
                .WithPostgreSqlTransportProducer("consumer");
            services.AddDbContext<BrandingTestDbContext>(options => options.UseNpgsql(dataSource));
            provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

            await using var scope = provider.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<BrandingTestDbContext>().Database.EnsureCreatedAsync(ct);
            return new PostgreSqlBrandingScenario(database, dataSource, provider);
        }
        catch (Exception creationFailure)
        {
            await PostgreSqlScenarioCleanup.DisposeResources(creationFailure, provider, dataSource, database);
            throw;
        }
    }

    /// <summary>Store options for the tests.</summary>
    public static BrandingStoreOptions StoreOptions() => new() { AllowedFontFamilies = Fonts, DefaultSettings = DefaultSettings() };

    /// <summary>Create scope for the tests.</summary>
    public AsyncServiceScope CreateScope() => provider.CreateAsyncScope();

    /// <summary>Scalar for the tests.</summary>
    public async Task<T> Scalar<T>(string sql, CancellationToken ct)
    {
        await using var command = dataSource.CreateCommand(sql);
        return (T)(await command.ExecuteScalarAsync(ct))!;
    }

    /// <summary>Dispose async for the tests.</summary>
    public async ValueTask DisposeAsync()
    {
        await PostgreSqlScenarioCleanup.DisposeResources(null, provider, dataSource, database);
    }

    /// <summary>Builds validated settings with the given brand name and optional logo address.</summary>
    /// <param name="brandName">The brand name.</param>
    /// <param name="logoUri">The logo address, or <see langword="null"/>.</param>
    /// <returns>The settings.</returns>
    internal static BrandingSettings Settings(string brandName, string? logoUri = null)
    {
        var dto = DefaultSettings();
        dto.BrandName = brandName;
        dto.LogoUri = logoUri;
        return BrandingSettings.Create(dto, Fonts).Value;
    }
}
