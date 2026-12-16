using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using SharedKernel.DocumentWorkflow.EntityFrameworkCore;
using SharedKernel.EntityFrameworkCore.Npgsql;

namespace SharedKernel.EntityFrameworkCore.Tests;

/// <summary>Builds the document workflow storage model offline and reports the tables and DDL it maps.</summary>
internal static class DocumentWorkflowModelProbe
{
    /// <summary>Registers the storage with the options and a PostgreSQL context that never connects and never shares a cached model.</summary>
    public static ServiceProvider Build(Action<DocumentWorkflowStorageOptions>? configure)
    {
        var services = new ServiceCollection();
        services.AddNpgsqlConstraintViolationParser();
        if (configure is null)
        {
            services.AddDocumentWorkflowStorage<DocumentWorkflowStorageTestContext>();
        }
        else
        {
            services.AddDocumentWorkflowStorage<DocumentWorkflowStorageTestContext>(configure);
        }

        services.AddDbContext<DocumentWorkflowStorageTestContext>(options => options.UseNpgsql(
            $"Host=localhost;Database=offline{Guid.NewGuid():N}").EnableServiceProviderCaching(false));
        return services.BuildServiceProvider();
    }

    /// <summary>Lists the relational tables of the model as schema.name.</summary>
    public static string[] ReadTables(ServiceProvider provider)
    {
        using var scope = provider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<DocumentWorkflowStorageTestContext>();
        return [.. context.GetService<IDesignTimeModel>().Model.GetRelationalModel().Tables.Select(table => $"{table.Schema}.{table.Name}")];
    }

    /// <summary>Generates the PostgreSQL DDL that creates the model.</summary>
    public static string GenerateSql(ServiceProvider provider)
    {
        using var scope = provider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<DocumentWorkflowStorageTestContext>();
        var model = context.GetService<IDesignTimeModel>().Model;
        var operations = context.GetService<IMigrationsModelDiffer>().GetDifferences(null, model.GetRelationalModel());
        return string.Join("\n", context.GetService<IMigrationsSqlGenerator>().Generate(operations, model).Select(command => command.CommandText));
    }
}
