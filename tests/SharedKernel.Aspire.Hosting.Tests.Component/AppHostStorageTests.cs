using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;

namespace SharedKernel.Aspire.Hosting.Tests.Component;

/// <summary>Tests the AppHost switch between ephemeral and persistent state, and the caches that outlive both.</summary>
public sealed class AppHostStorageTests
{
    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("Ephemeral", false)]
    [InlineData("ephemeral", false)]
    [InlineData("Persistent", true)]
    [InlineData("persistent", true)]
    public void State_is_kept_only_when_the_app_host_is_set_to_persistent(string? setting, bool expected)
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);
        builder.Configuration["AppHost:Persistence"] = setting;

        // Act
        var kept = builder.KeepsState();

        // Assert
        kept.ShouldBe(expected);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Ephemeral")]
    [InlineData("Persistent")]
    public void A_publish_always_keeps_state(string? setting)
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder(["--operation", "publish"]);
        builder.Configuration["AppHost:Persistence"] = setting;
        var database = builder.AddContainer("database", "image");

        // Act
        database.WithPersistentState(static state => state.WithVolume("database-data", "/data"));

        // Assert
        builder.KeepsState().ShouldBeTrue();
        database.Resource.Annotations.OfType<ContainerMountAnnotation>().ShouldHaveSingleItem().Source.ShouldBe("database-data");
    }

    [Theory]
    [InlineData("maybe")]
    [InlineData("true")]
    [InlineData("1")]
    public void An_unknown_setting_is_refused_instead_of_guessed(string setting)
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);
        builder.Configuration["AppHost:Persistence"] = setting;

        // Act
        Action read = () => _ = builder.KeepsState();

        // Assert
        var message = read.ShouldThrow<InvalidOperationException>().Message;
        message.ShouldContain("AppHost:Persistence", StringComparison.Ordinal);
        message.ShouldContain("Ephemeral", StringComparison.Ordinal);
        message.ShouldContain("Persistent", StringComparison.Ordinal);
    }

    [Fact]
    public void The_command_line_decides_over_earlier_settings()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder(["--AppHost:Persistence=Persistent"]);

        // Act
        var kept = builder.KeepsState();

        // Assert
        kept.ShouldBeTrue();
    }

    [Theory]
    [InlineData("Ephemeral", 0)]
    [InlineData("Persistent", 1)]
    public void Storage_for_state_is_configured_only_when_state_is_kept(string setting, int expectedMounts)
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([$"--AppHost:Persistence={setting}"]);
        var database = builder.AddContainer("database", "image");

        // Act
        var returned = database.WithPersistentState(static state => state.WithVolume("database-data", "/data"));

        // Assert
        returned.ShouldBeSameAs(database);
        database.Resource.Annotations.OfType<ContainerMountAnnotation>().Count().ShouldBe(expectedMounts);
    }

    [Theory]
    [InlineData("Ephemeral")]
    [InlineData("Persistent")]
    public void A_cache_keeps_its_exact_volume_name_in_both_modes(string setting)
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([$"--AppHost:Persistence={setting}"]);
        var models = builder.AddContainer("models", "image");

        // Act
        models.WithCacheVolume("shared-model-cache", "/root/.models", isReadOnly: true);

        // Assert
        var mount = models.Resource.Annotations.OfType<ContainerMountAnnotation>().ShouldHaveSingleItem();
        mount.Type.ShouldBe(ContainerMountType.Volume);
        mount.Source.ShouldBe("shared-model-cache");
        mount.Target.ShouldBe("/root/.models");
        mount.IsReadOnly.ShouldBeTrue();
    }

    [Fact]
    public void A_cache_without_a_name_or_target_is_refused()
    {
        // Arrange
        var builder = DistributedApplication.CreateBuilder([]);
        var models = builder.AddContainer("models", "image");

        // Act
        Action withoutName = () => models.WithCacheVolume(" ", "/cache");
        Action withoutTarget = () => models.WithCacheVolume("cache", " ");

        // Assert
        withoutName.ShouldThrow<ArgumentException>().ParamName.ShouldBe("name");
        withoutTarget.ShouldThrow<ArgumentException>().ParamName.ShouldBe("target");
    }
}
