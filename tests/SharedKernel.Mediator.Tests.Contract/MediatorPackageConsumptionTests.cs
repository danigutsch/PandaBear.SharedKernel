using SharedKernel.Testing;

namespace SharedKernel.Mediator.Tests.Contract;

/// <summary>Packs the Mediator packages into a local feed and verifies that a fresh project can consume them.</summary>
/// <param name="packageFeed">The fixture that supplies the local package feed shared by these tests.</param>
[Collection(MediatorPackageFeedSharing.Name)]
[Trait(TestTraitNames.CategoryName, "PackageConsumption")]
public sealed class MediatorPackageConsumptionTests(MediatorPackageFeedFixture packageFeed)
{
    private const string GeneratedAsyncScopeCreation =
        "await using var scope = global::Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions.CreateAsyncScope(scopeFactory);";
    private const string GeneratedSynchronousScopeCreation = "scopeFactory.CreateScope()";

    [Fact]
    public async Task Abstractions_package_can_be_consumed_by_a_fresh_project()
    {
        // Arrange
        using var workspace = packageFeed.CreateWorkspace("MediatorAbstractionsConsumer");
        workspace.WriteProject(
            $$"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>{{TestTargetFramework.Moniker}}</TargetFramework>
                <ImplicitUsings>enable</ImplicitUsings>
                <Nullable>enable</Nullable>
              </PropertyGroup>
              <ItemGroup>
                {{workspace.GetPackageReference("PandaBear.SharedKernel.Mediator.Abstractions")}}
              </ItemGroup>
            </Project>
            """,
            ("Consumer.cs", """
            using SharedKernel.Mediator;

            namespace Consumer;

            public sealed record LookupTour(string Code) : IQuery<string>;

            public static class Requests
            {
                public static IRequest<string> Create()
                {
                    return new LookupTour("VT-42");
                }
            }
            """));

        // Act
        var buildOutput = await workspace.Build();

        // Assert
        buildOutput.ShouldHaveSucceeded();
    }

    [Fact]
    public async Task Runtime_and_source_generator_packages_can_be_consumed_by_a_fresh_project()
    {
        // Arrange
        using var workspace = packageFeed.CreateWorkspace("MediatorGeneratedConsumer");
        GeneratedMediatorPackageConsumerProjects.Write(workspace, packageFeed);

        // Act
        var buildOutput = await workspace.Build();
        var runOutput = await workspace.Run();
        var appMediatorFiles = workspace.GetGeneratedFiles("SharedKernel.Mediator.Generated.AppMediator.g.cs");
        var dependencyInjectionFiles = workspace.GetGeneratedFiles("SharedKernel.Mediator.Generated.DependencyInjection.g.cs");

        // Assert
        buildOutput.ShouldHaveSucceeded();
        runOutput.ShouldContain("result=VT-42", StringComparison.Ordinal);
        runOutput.ShouldContain("handler-pipeline-same-within-scope=true", StringComparison.Ordinal);
        runOutput.ShouldContain("handler-pipeline-different-across-scopes=true", StringComparison.Ordinal);
        appMediatorFiles.ShouldNotBeEmpty();
        dependencyInjectionFiles.ShouldNotBeEmpty();
    }

    [Fact]
    public async Task Mediator_and_integration_event_generators_compose_without_runtime_type_recovery()
    {
        // Arrange
        using var workspace = packageFeed.CreateWorkspace("MessagingGeneratedConsumer");
        GeneratedMessagingPackageConsumerProjects.Write(workspace, packageFeed);

        // Act
        var buildOutput = await workspace.Build();
        var runOutput = await workspace.Run();
        var mediatorDependencyInjection = workspace.GetGeneratedFiles("SharedKernel.Mediator.Generated.DependencyInjection.g.cs")
            .Select(File.ReadAllText)
            .ShouldHaveSingleItem();
        var integrationEventGeneration = workspace.GetGeneratedFiles("SharedKernel.Messaging.IntegrationEvents.GeneratedIntegrationEvents.g.cs")
            .Select(File.ReadAllText)
            .ShouldHaveSingleItem();

        // Assert
        buildOutput.ShouldHaveSucceeded();
        runOutput.ShouldContain("handled=019bfab5-71f0-7d01-940b-e857478d0a32;payload=true;asyncDisposed=1", StringComparison.Ordinal);
        mediatorDependencyInjection.ShouldNotContain("IDomainEventDispatcher", StringComparison.Ordinal);
        integrationEventGeneration.ShouldContain("GeneratedIntegrationEventSerializer", StringComparison.Ordinal);
        integrationEventGeneration.ShouldContain("GeneratedIntegrationEventEnvelopePublisher", StringComparison.Ordinal);
        integrationEventGeneration.ShouldNotContain("IServiceProvider", StringComparison.Ordinal);
        integrationEventGeneration.ShouldContain(
            GeneratedAsyncScopeCreation,
            StringComparison.Ordinal);
        integrationEventGeneration.ShouldNotContain(GeneratedSynchronousScopeCreation, StringComparison.Ordinal);
        integrationEventGeneration.ShouldContain(
            "TryAddScoped<global::SharedKernel.Messaging.IntegrationEvents.IIntegrationEventHandler<global::Consumer.TourCreatedIntegrationEvent>, global::Consumer.TourCreatedIntegrationEventHandler>",
            StringComparison.Ordinal);
        integrationEventGeneration.ShouldNotContain("GeneratedIntegrationEventHandlerForwarder", StringComparison.Ordinal);
        integrationEventGeneration.ShouldNotContain("ContractRegistration", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Runtime_and_source_generator_packages_can_be_published_by_a_fresh_project()
    {
        // Arrange
        using var workspace = packageFeed.CreateWorkspace("MediatorPublishedConsumer");
        GeneratedMediatorPackageConsumerProjects.Write(workspace, packageFeed);

        // Act
        var publishOutput = await workspace.Publish("-c", "Release");
        var publishDirectory = workspace.GetPublishDirectory();
        var publishDirectoryExists = Directory.Exists(publishDirectory);

        // Assert
        publishOutput.ShouldNotBeEmpty();
        publishDirectoryExists.ShouldBeTrue();
        Directory.GetFiles(publishDirectory, "*", SearchOption.TopDirectoryOnly).ShouldNotBeEmpty();
    }

    [Fact]
    public async Task Runtime_and_source_generator_packages_report_aot_publish_metrics()
    {
        // Arrange
        using var workspace = packageFeed.CreateWorkspace("MediatorAotMetricsConsumer");
        GeneratedMediatorPackageConsumerProjects.Write(workspace, packageFeed);
        var runtimeIdentifier = PackageConsumptionMetrics.GetCurrentRuntimeIdentifier();

        // Act
        var publishOutput = await workspace.Publish(
            "-c",
            "Release",
            "-r",
            runtimeIdentifier,
            "--self-contained",
            "true",
            "-p:PublishAot=true");
        var publishDirectory = workspace.GetPublishDirectory(runtimeIdentifier: runtimeIdentifier);
        var publishedExecutable = workspace.GetPublishedExecutablePath(runtimeIdentifier);
        var generatedSourceSize = PackageConsumptionMetrics.GetGeneratedSourceSize(workspace);
        var trimWarningCount = PackageConsumptionMetrics.CountTrimWarnings(publishOutput);
        var coldStartMeasurement = await PackageConsumptionMetrics.RunPublishedExecutable(publishedExecutable);
        var runtimeMetrics = PackageConsumptionMetrics.ParseRuntimeMetrics(coldStartMeasurement.Output);
        var nativeBinarySize = new FileInfo(publishedExecutable).Length;
        var publishDirectoryExists = Directory.Exists(publishDirectory);
        var publishedExecutableExists = File.Exists(publishedExecutable);

        // Assert
        publishOutput.ShouldNotBeEmpty();
        publishDirectoryExists.ShouldBeTrue();
        publishedExecutableExists.ShouldBeTrue();
        trimWarningCount.ShouldBe(0);
        nativeBinarySize.ShouldBeGreaterThan(0, "Native binary size must be greater than zero.");
        coldStartMeasurement.Duration.ShouldBeGreaterThan(TimeSpan.Zero, "Cold start time must be measurable.");
        runtimeMetrics.FirstDispatch.ShouldBeGreaterThan(TimeSpan.Zero, "First dispatch time must be measurable.");
        runtimeMetrics.SteadyStateDispatch.ShouldBeGreaterThan(TimeSpan.Zero, "Steady-state dispatch time must be measurable.");
        generatedSourceSize.ShouldBeGreaterThan(0, "Generated source size must be greater than zero.");
        coldStartMeasurement.Output.ShouldContain("pipeline-before=LookupTour", StringComparison.Ordinal);
        coldStartMeasurement.Output.ShouldContain("pipeline-after=LookupTour", StringComparison.Ordinal);
        coldStartMeasurement.Output.ShouldContain("notification-handled=VT-42", StringComparison.Ordinal);
        coldStartMeasurement.Output.ShouldContain("stream-count=3", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Analyzer_package_produces_diagnostics_for_missing_cancellation_forwarding()
    {
        // Arrange
        using var workspace = packageFeed.CreateWorkspace("MediatorAnalyzerConsumer");
        workspace.WriteProject(
            $$"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>{{TestTargetFramework.Moniker}}</TargetFramework>
                <ImplicitUsings>enable</ImplicitUsings>
                <Nullable>enable</Nullable>
              </PropertyGroup>
              <ItemGroup>
                {{workspace.GetPackageReference("PandaBear.SharedKernel.Mediator.Abstractions")}}
                {{workspace.GetPackageReference("PandaBear.SharedKernel.Mediator.Analyzers", "PrivateAssets=\"all\" IncludeAssets=\"build;analyzers;buildTransitive\"")}}
              </ItemGroup>
            </Project>
            """,
            ("Consumer.cs", MediatorConsumerSources.CancellationNotForwarded));

        // Act
        var buildOutput = await workspace.Build();

        // Assert
        buildOutput.ShouldContain("SKMED006", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Code_fix_package_forwards_available_cancellation_token()
    {
        // Arrange
        using var workspace = packageFeed.CreateWorkspace("MediatorCodeFixConsumer");
        workspace.WriteProject(
            $$"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>{{TestTargetFramework.Moniker}}</TargetFramework>
                <ImplicitUsings>enable</ImplicitUsings>
                <Nullable>enable</Nullable>
              </PropertyGroup>
              <ItemGroup>
                {{workspace.GetPackageReference("PandaBear.SharedKernel.Mediator.Abstractions")}}
                {{workspace.GetPackageReference("PandaBear.SharedKernel.Mediator.Analyzers", "PrivateAssets=\"all\" IncludeAssets=\"build;analyzers;buildTransitive\"")}}
                {{workspace.GetPackageReference("PandaBear.SharedKernel.Mediator.CodeFixes", "PrivateAssets=\"all\" IncludeAssets=\"build;analyzers;buildTransitive\"")}}
              </ItemGroup>
            </Project>
            """,
            ("Consumer.cs", MediatorConsumerSources.CancellationNotForwarded));

        var buildOutputBefore = await workspace.Build();
        buildOutputBefore.ShouldContain("SKMED006", StringComparison.Ordinal);

        // Act
        await workspace.Format("SKMED006");
        var buildOutputAfter = await workspace.Build();

        // Assert
        buildOutputAfter.ShouldNotContain("SKMED006", StringComparison.Ordinal);
        buildOutputAfter.ShouldHaveSucceeded();
    }

    [Fact]
    public async Task Abstractions_are_available_transitively_through_runtime_package()
    {
        // Arrange
        using var workspace = packageFeed.CreateWorkspace("MediatorTransitiveConsumer");
        workspace.WriteProject(
            $$"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>{{TestTargetFramework.Moniker}}</TargetFramework>
                <ImplicitUsings>enable</ImplicitUsings>
                <Nullable>enable</Nullable>
              </PropertyGroup>
              <ItemGroup>
                {{workspace.GetPackageReference("PandaBear.SharedKernel.Mediator")}}
              </ItemGroup>
            </Project>
            """,
            ("Consumer.cs", """
            using System.Threading;
            using System.Threading.Tasks;
            using SharedKernel.Mediator;

            namespace Consumer;

            // IQuery<string> comes from SharedKernel.Mediator.Abstractions — transitively referenced
            public sealed record LookupTour(string Code) : IQuery<string>;

            public sealed class LookupTourHandler : IQueryHandler<LookupTour, string>
            {
                public ValueTask<string> Handle(LookupTour request, CancellationToken ct)
                    => ValueTask.FromResult(request.Code);
            }
            """));

        // Act
        var buildOutput = await workspace.Build();

        // Assert
        buildOutput.ShouldHaveSucceeded();
    }

    [Fact]
    public async Task Source_generator_privateassets_prevents_transitive_generation()
    {
        // Arrange
        const string libraryName = "MediatorLibraryModule";
        const string consumerName = "MediatorLibraryConsumer";

        using var workspace = packageFeed.CreateWorkspace(consumerName);

        workspace.WriteAdditionalProject(
            libraryName,
            $$"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>{{TestTargetFramework.Moniker}}</TargetFramework>
                <ImplicitUsings>enable</ImplicitUsings>
                <Nullable>enable</Nullable>
                <EmitCompilerGeneratedFiles>true</EmitCompilerGeneratedFiles>
                <CompilerGeneratedFilesOutputPath>Generated</CompilerGeneratedFilesOutputPath>
              </PropertyGroup>
              <ItemGroup>
                <Compile Remove="Generated/**/*.cs" />
              </ItemGroup>
              <ItemGroup>
                {{workspace.GetPackageReference("PandaBear.SharedKernel.Mediator")}}
                {{workspace.GetPackageReference("PandaBear.SharedKernel.Mediator.SourceGenerator", "PrivateAssets=\"all\" IncludeAssets=\"build;analyzers;buildTransitive\"")}}
              </ItemGroup>
            </Project>
            """,
            ("AssemblyInfo.cs", """
            using SharedKernel.Mediator;

            [assembly: MediatorModule]
            """),
            ("Handler.cs", MediatorConsumerSources.LookupTourHandler("MediatorLibraryModule")));

        workspace.WriteProject(
            $$"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>{{TestTargetFramework.Moniker}}</TargetFramework>
                <ImplicitUsings>enable</ImplicitUsings>
                <Nullable>enable</Nullable>
                <EmitCompilerGeneratedFiles>true</EmitCompilerGeneratedFiles>
                <CompilerGeneratedFilesOutputPath>Generated</CompilerGeneratedFilesOutputPath>
              </PropertyGroup>
              <ItemGroup>
                {{workspace.GetProjectReference(libraryName)}}
              </ItemGroup>
            </Project>
            """,
            ("Consumer.cs", """
            using System.Threading;
            using System.Threading.Tasks;
            using MediatorLibraryModule;

            namespace Consumer;

            public static class Program
            {
                public static async Task Main()
                {
                    var handler = new LookupTourHandler();
                    var result = await handler.Handle(new LookupTour("VT-42"), CancellationToken.None);
                    System.Console.WriteLine(result);
                }
            }
            """));

        // Act
        await workspace.BuildProject(libraryName);
        var consumerBuildOutput = await workspace.Build();

        // Assert
        consumerBuildOutput.ShouldHaveSucceeded();

        var libraryGeneratedFiles = workspace.GetAdditionalProjectGeneratedFiles(libraryName, "SharedKernel.Mediator.Generated.AppMediator.g.cs");
        var consumerGeneratedFiles = workspace.GetGeneratedFiles("SharedKernel.Mediator.Generated.AppMediator.g.cs");

        libraryGeneratedFiles.ShouldNotBeEmpty();
        consumerGeneratedFiles.ShouldBeEmpty();
    }

    [Fact]
    public async Task Multi_project_module_composition_registers_all_handlers()
    {
        // Arrange
        const string moduleName = "MediatorModuleA";
        const string appName = "MediatorComposedApp";

        using var workspace = packageFeed.CreateWorkspace(appName);

        workspace.WriteAdditionalProject(
            moduleName,
            $$"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>{{TestTargetFramework.Moniker}}</TargetFramework>
                <ImplicitUsings>enable</ImplicitUsings>
                <Nullable>enable</Nullable>
              </PropertyGroup>
              <ItemGroup>
                {{workspace.GetPackageReference("PandaBear.SharedKernel.Mediator.Abstractions")}}
              </ItemGroup>
            </Project>
            """,
            ("AssemblyInfo.cs", """
            using SharedKernel.Mediator;

            [assembly: MediatorModule]
            """),
            ("Handler.cs", """
            using System.Threading;
            using System.Threading.Tasks;
            using SharedKernel.Mediator;

            namespace MediatorModuleA;

            public sealed record GetTourName(int Id) : IQuery<string>;

            public sealed class GetTourNameHandler : IQueryHandler<GetTourName, string>
            {
                public ValueTask<string> Handle(GetTourName request, CancellationToken ct)
                    => ValueTask.FromResult($"Tour-{request.Id}");
            }
            """));

        var appFiles = new (string FileName, string Content)[]
        {
            ("LookupTour.cs", MediatorConsumerSources.LookupTourHandler("MediatorComposedApp")),
            ("MediatorHarness.cs", MediatorConsumerSourceTemplates.CreateHarness("MediatorComposedApp")),
            ("Program.cs", """
            using MediatorComposedApp;
            using MediatorModuleA;

            using var harness = MediatorHarness.Create();

            var lookupResult = await harness.Mediator.Send(new LookupTour("VT-42"), CancellationToken.None);
            var getTourResult = await harness.Mediator.Send(new GetTourName(7), CancellationToken.None);

            Console.WriteLine($"lookup={lookupResult}");
            Console.WriteLine($"getTour={getTourResult}");
            """)
        };

        workspace.WriteProject(
            $$"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>{{TestTargetFramework.Moniker}}</TargetFramework>
                <OutputType>Exe</OutputType>
                <ImplicitUsings>enable</ImplicitUsings>
                <Nullable>enable</Nullable>
              </PropertyGroup>
              <ItemGroup>
                {{workspace.GetProjectReference(moduleName)}}
                {{workspace.GetPackageReference("PandaBear.SharedKernel.Mediator.Abstractions")}}
                {{workspace.GetPackageReference("PandaBear.SharedKernel.Mediator")}}
                {{workspace.GetPackageReference("PandaBear.SharedKernel.Mediator.SourceGenerator", "PrivateAssets=\"all\" IncludeAssets=\"build;analyzers;buildTransitive\"")}}
                <PackageReference Include="Microsoft.Extensions.DependencyInjection" Version="{{packageFeed.DependencyInjectionPackageVersion}}" />
              </ItemGroup>
            </Project>
            """,
            appFiles);

        // Act
        var buildOutput = await workspace.Build();
        var runOutput = await workspace.Run();

        // Assert
        buildOutput.ShouldHaveSucceeded();
        runOutput.ShouldContain("lookup=VT-42", StringComparison.Ordinal);
        runOutput.ShouldContain("getTour=Tour-7", StringComparison.Ordinal);
    }

}
