using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.EntityFrameworkCore;

namespace SharedKernel.Aspire.Hosting.Tests.Component;

/// <summary>Tests WithEFMigrations: the startup project waits for its migrations, and a deployment gets them as files only.</summary>
public sealed class EFMigrationsTests
{
    private const string MigrationsProject = "../Store/Store.csproj";
    private const string ContextTypeName = "Store.StoreDbContext";

    [Fact]
    public void The_startup_project_waits_for_the_migrations_and_they_wait_for_the_database()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);
        var database = builder.AddPostgres("server").AddDatabase("store-database");
        var initializer = builder.AddDotnetProject("initializer", StartupProject.Path);

        // Act
        var returned = initializer.WithEFMigrations("store-migrations", MigrationsProject, ContextTypeName, database);

        // Assert
        returned.ShouldBeSameAs(initializer);
        var migrations = builder.Resources.OfType<EFMigrationResource>().ShouldHaveSingleItem();
        migrations.Name.ShouldBe("store-migrations");
        migrations.DbContextTypeName.ShouldBe(ContextTypeName);
        migrations.MigrationsProjectPath.ShouldNotBeNull().ShouldEndWith("Store.csproj", StringComparison.Ordinal);
        initializer.Resource.Annotations.OfType<WaitAnnotation>()
            .ShouldHaveSingleItem(wait => wait.Resource == migrations).WaitType.ShouldBe(WaitType.WaitForCompletion);
        migrations.Annotations.OfType<WaitAnnotation>().Select(static wait => wait.Resource).ShouldContain(database.Resource);
    }

    [Fact]
    public void Publishing_writes_a_bundle_and_an_idempotent_script()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder(["--operation", "publish", "--publisher", "manifest"]);
        var database = builder.AddPostgres("server").AddDatabase("store-database");

        // Act
        builder.AddDotnetProject("initializer", StartupProject.Path)
            .WithEFMigrations("store-migrations", MigrationsProject, ContextTypeName, database);

        // Assert
        var migrations = builder.Resources.OfType<EFMigrationResource>().ShouldHaveSingleItem();
        migrations.PublishAsMigrationBundle.ShouldBeTrue();
        migrations.PublishAsMigrationScript.ShouldBeTrue();
        migrations.ScriptIdempotent.ShouldBeTrue();
    }

    [Fact]
    public void The_manifest_lists_neither_the_migrations_nor_their_tool()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder(["--operation", "publish", "--publisher", "manifest"]);
        var database = builder.AddPostgres("server").AddDatabase("store-database");
        var initializer = builder.AddDotnetProject("initializer", StartupProject.Path);
        IResource[] deployed = [.. builder.Resources];

        // Act
        initializer.WithEFMigrations("store-migrations", MigrationsProject, ContextTypeName, database);

        // Assert
        var added = builder.Resources.Except(deployed).ToArray();
        added.Length.ShouldBe(2);
        added.Where(static resource => !resource.IsExcludedFromPublish()).ShouldBeEmpty();
        initializer.Resource.IsExcludedFromPublish().ShouldBeFalse();
    }

    [Fact]
    public void The_startup_project_shares_no_environment_callback_with_the_tools_of_several_contexts()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);
        var server = builder.AddPostgres("server");
        var store = server.AddDatabase("store-database");
        var audit = server.AddDatabase("audit-database");
        var initializer = builder.AddDotnetProject("initializer", StartupProject.Path).WithReference(store).WithReference(audit);

        // Act
        initializer
            .WithEFMigrations("store-migrations", MigrationsProject, ContextTypeName, store)
            .WithEFMigrations("audit-migrations", "../Audit/Audit.csproj", "Audit.AuditDbContext", audit);

        // Assert
        var own = initializer.Resource.Annotations.OfType<EnvironmentCallbackAnnotation>().ToArray();
        own.ShouldNotBeEmpty();
        var others = builder.Resources.Where(resource => resource != initializer.Resource)
            .SelectMany(static resource => resource.Annotations.OfType<EnvironmentCallbackAnnotation>());
        own.Intersect(others).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(" ", MigrationsProject, ContextTypeName, "name")]
    [InlineData("store-migrations", " ", ContextTypeName, "migrationsProjectPath")]
    [InlineData("store-migrations", MigrationsProject, " ", "contextTypeName")]
    public void A_blank_name_path_or_context_is_rejected(string name, string path, string context, string parameter)
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);
        var database = builder.AddPostgres("server").AddDatabase("store-database");
        var initializer = builder.AddDotnetProject("initializer", StartupProject.Path);

        // Act
        Action act = () => initializer.WithEFMigrations(name, path, context, database);

        // Assert
        act.ShouldThrow<ArgumentException>().ParamName.ShouldBe(parameter);
    }
}
