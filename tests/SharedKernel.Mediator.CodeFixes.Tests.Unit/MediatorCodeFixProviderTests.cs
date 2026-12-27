using Microsoft.CodeAnalysis.CodeFixes;
using SharedKernel.Testing;

namespace SharedKernel.Mediator.CodeFixes.Tests.Unit;

/// <summary>
/// Verifies safe fixes for the currently implemented mediator diagnostics.
/// </summary>
[Trait(TestTraitNames.ScopeName, "unit")]
[Trait(TestTraitNames.AreaName, "SharedKernel.Mediator.CodeFixes")]
public sealed class MediatorCodeFixProviderTests
{
    [Theory]
    [InlineData(MediatorDiagnosticIds.HandlerReturnTypeMismatch)]
    [InlineData(MediatorDiagnosticIds.NonIteratorStreamHandlerHasCancellationToken)]
    [InlineData(MediatorDiagnosticIds.InvalidPipelineGenericArity)]
    [InlineData(MediatorDiagnosticIds.HandlerShouldNotCallSender)]
    public async Task Analyzer_only_diagnostics_do_not_offer_code_actions(string diagnosticId)
    {
        // Arrange
        const string source = """
            namespace Demo;

            public sealed class Sample
            {
                public void Execute()
                {
                }
            }
            """;
        var scenario = await CodeFixScenario.Reported(CodeFixTestWorkspace.Create(source), diagnosticId, "Execute()");

        // Act
        var codeActions = await scenario.GetCodeActions();

        // Assert
        codeActions.ShouldBeEmpty();
    }

    private const string MissingArgumentDiagnosticId = "CS7036";
    private const string InvalidRequestArgumentDiagnosticId = "CS1503";

    [Fact]
    public async Task Missing_request_generates_handler_file()
    {
        // Arrange
        const string source = """
            using SharedKernel.Mediator;

            namespace Demo;

            public sealed record MissingTour(int Id) : IQuery<string>;
            """;
        var scenario = await CodeFixScenario.MissingHandler(CodeFixTestWorkspace.Create(source));

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        fix.DocumentText("MissingTourHandler.cs").ShouldContain("public sealed class MissingTourHandler", StringComparison.Ordinal);
        fix.DocumentText("MissingTourHandler.cs").ShouldContain("IQueryHandler<global::Demo.MissingTour, string>", StringComparison.Ordinal);
        fix.GeneratorDiagnostics.ShouldNotContain(static candidate => candidate.Id == MediatorDiagnosticIds.MissingHandler);
    }

    [Fact]
    public void Fixable_diagnostic_IDs_match_registered_mediator_fixes()
    {
        // Arrange
        var provider = new MediatorCodeFixProvider();

        // Act
        var diagnosticIds = provider.FixableDiagnosticIds
            .OrderBy(static id => id, StringComparer.Ordinal)
            .ToArray();

        // Assert
        diagnosticIds.ShouldBe([
                InvalidRequestArgumentDiagnosticId,
                MissingArgumentDiagnosticId,
                MediatorDiagnosticIds.MissingHandler,
                MediatorDiagnosticIds.InvalidHandlerSignature,
                MediatorDiagnosticIds.MissingCancellationToken,
                MediatorDiagnosticIds.MissingCancellationForwarding,
                MediatorDiagnosticIds.MissingEnumeratorCancellation,
                MediatorDiagnosticIds.InaccessibleRegistrationType,
                MediatorDiagnosticIds.MissingModuleMarker,
            ]);
    }

    [Fact]
    public void Fix_all_is_advertised_only_for_safe_diagnostics()
    {
        // Arrange
        var provider = new MediatorCodeFixProvider();

        // Act
        var supportedDiagnosticIds = provider.GetFixAllProvider()
            .GetSupportedFixAllDiagnosticIds(provider)
            .OrderBy(static id => id, StringComparer.Ordinal)
            .ToArray();

        // Assert
        supportedDiagnosticIds.ShouldBe([
                InvalidRequestArgumentDiagnosticId,
                MissingArgumentDiagnosticId,
                MediatorDiagnosticIds.MissingHandler,
                MediatorDiagnosticIds.MissingCancellationToken,
                MediatorDiagnosticIds.MissingEnumeratorCancellation,
                MediatorDiagnosticIds.MissingModuleMarker,
            ]);
        supportedDiagnosticIds.ShouldNotContain(MediatorDiagnosticIds.InvalidHandlerSignature);
        supportedDiagnosticIds.ShouldNotContain(MediatorDiagnosticIds.MissingCancellationForwarding);
        supportedDiagnosticIds.ShouldNotContain(MediatorDiagnosticIds.InaccessibleRegistrationType);
        supportedDiagnosticIds.ShouldNotContain(MediatorDiagnosticIds.NotificationHandlersRequireExplicitOrder);
        supportedDiagnosticIds.ShouldNotContain(MediatorDiagnosticIds.DuplicateNotificationHandlerOrder);
        supportedDiagnosticIds.ShouldNotContain(MediatorDiagnosticIds.InvalidPipelineGenericArity);
        supportedDiagnosticIds.ShouldNotContain(MediatorDiagnosticIds.DuplicatePipelineOrder);
        supportedDiagnosticIds.ShouldNotContain(MediatorDiagnosticIds.NeverAppliesPipeline);
        supportedDiagnosticIds.ShouldNotContain(MediatorDiagnosticIds.UnboundPipelineConstraints);
        supportedDiagnosticIds.ShouldNotContain(MediatorDiagnosticIds.HandlerShouldNotCallSender);
    }

    [Fact]
    public void Fix_all_provider_throws_when_original_provider_is_null()
    {
        // Arrange
        var fixAllProvider = new MediatorCodeFixProvider().GetFixAllProvider();

        // Act
        var exception = ShouldAssertionExtensions.ShouldThrow<ArgumentNullException>((Func<object?>)(() => fixAllProvider.GetSupportedFixAllDiagnosticIds(null!)));

        // Assert
        exception.ParamName.ShouldBe("originalCodeFixProvider");
    }

    [Fact]
    public void Fix_all_provider_exposes_the_batch_fixer_scopes()
    {
        // Arrange
        var fixAllProvider = new MediatorCodeFixProvider().GetFixAllProvider();

        // Act
        var supportedScopes = fixAllProvider.GetSupportedFixAllScopes()
            .OrderBy(static scope => scope)
            .ToArray();
        var expectedScopes = WellKnownFixAllProviders.BatchFixer
            .GetSupportedFixAllScopes()
            .OrderBy(static scope => scope)
            .ToArray();

        // Assert
        supportedScopes.ShouldBe(expectedScopes);
    }

    [Fact]
    public async Task Missing_request_interface_adds_irequest_response_type()
    {
        // Arrange
        const string source = """
            using SharedKernel.Mediator;

            namespace Demo;

            public sealed record MissingTour(int Id);

            public sealed class TourFacade(ISender sender)
            {
                public ValueTask<string> Load(CancellationToken ct)
                {
                    return sender.Send<string>(new MissingTour(42), ct);
                }
            }
            """;
        var scenario = await CodeFixScenario.InvalidRequestArgument(CodeFixTestWorkspace.Create(source), "MissingTour(42)");

        // Act
        var fix = await scenario.ApplyFix(CodeFixTitles.AddRequestInterface("IRequest<string>"));

        // Assert
        fix.ShouldDeclareRequest("MissingTour(int Id)", "IRequest<string>");
    }

    [Fact]
    public async Task Missing_request_interface_adds_iquery_response_type_when_query_handler_exists()
    {
        // Arrange
        const string source = """
            using SharedKernel.Mediator;

            namespace Demo;

            public sealed record MissingTour(int Id);

            public sealed class MissingTourHandler : IQueryHandler<MissingTour, string>
            {
                public ValueTask<string> Handle(MissingTour request, CancellationToken ct)
                {
                    return ValueTask.FromResult(request.Id.ToString());
                }
            }

            public sealed class TourFacade(ISender sender)
            {
                public ValueTask<string> Load(CancellationToken ct)
                {
                    return sender.Send<string>(new MissingTour(42), ct);
                }
            }
            """;
        var scenario = await CodeFixScenario.InvalidRequestArgument(CodeFixTestWorkspace.Create(source), "MissingTour(42)");

        // Act
        var fix = await scenario.ApplyFix(CodeFixTitles.AddRequestInterface("IQuery<string>"));

        // Assert
        fix.ShouldDeclareRequest("MissingTour(int Id)", "IQuery<string>");
    }

    [Fact]
    public async Task Missing_request_interface_adds_icommand_response_type_when_command_handler_exists()
    {
        // Arrange
        const string source = """
            using SharedKernel.Mediator;

            namespace Demo;

            public sealed record CreateTour(string Name);

            public sealed class CreateTourHandler : ICommandHandler<CreateTour, int>
            {
                public ValueTask<int> Handle(CreateTour request, CancellationToken ct)
                {
                    return ValueTask.FromResult(request.Name.Length);
                }
            }

            public sealed class TourFacade(ISender sender)
            {
                public ValueTask<int> Create(CancellationToken ct)
                {
                    return sender.Send<int>(new CreateTour("Rome"), ct);
                }
            }
            """;
        var scenario = await CodeFixScenario.InvalidRequestArgument(CodeFixTestWorkspace.Create(source), "CreateTour(\"Rome\")");

        // Act
        var fix = await scenario.ApplyFix(CodeFixTitles.AddRequestInterface("ICommand<int>"));

        // Assert
        fix.ShouldDeclareRequest("CreateTour(string Name)", "ICommand<int>");
    }

    [Fact]
    public async Task Missing_request_interface_adds_icommand_when_void_command_handler_exists()
    {
        // Arrange
        const string source = """
            using SharedKernel.Mediator;

            namespace Demo;

            public sealed record ArchiveTour(int Id);

            public sealed class ArchiveTourHandler : ICommandHandler<ArchiveTour>
            {
                public ValueTask<Unit> Handle(ArchiveTour request, CancellationToken ct)
                {
                    return ValueTask.FromResult(Unit.Value);
                }
            }

            public sealed class TourFacade(ISender sender)
            {
                public ValueTask<Unit> Archive(CancellationToken ct)
                {
                    return sender.Send<Unit>(new ArchiveTour(42), ct);
                }
            }
            """;
        var scenario = await CodeFixScenario.InvalidRequestArgument(CodeFixTestWorkspace.Create(source), "ArchiveTour(42)");

        // Act
        var fix = await scenario.ApplyFix(CodeFixTitles.AddRequestInterface("ICommand"));

        // Assert
        fix.ShouldDeclareRequest("ArchiveTour(int Id)", "ICommand");
    }

    [Fact]
    public async Task Missing_request_interface_does_not_register_when_request_already_implements_a_mediator_interface()
    {
        // Arrange
        const string source = """
            using SharedKernel.Mediator;

            namespace Demo;

            public sealed record MissingTour(int Id) : IRequest<string>;

            public sealed class TourFacade(ISender sender)
            {
                public ValueTask<string> Load(CancellationToken ct)
                {
                    return sender.Send<string>(new MissingTour(42), ct);
                }
            }
            """;
        var scenario = await CodeFixScenario.InvalidRequestArgument(CodeFixTestWorkspace.Create(source), "MissingTour(42)");

        // Act
        var codeActions = await scenario.GetCodeActions();

        // Assert
        codeActions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Missing_request_interface_does_not_register_for_non_send_invocation()
    {
        // Arrange
        const string source = """
            using SharedKernel.Mediator;

            namespace Demo;

            public sealed record MissingTour(int Id);

            public sealed class TourFacade
            {
                public ValueTask<string> Load(MissingTour request, CancellationToken ct)
                {
                    return Handle(request, ct);
                }

                private static ValueTask<string> Handle(MissingTour request, CancellationToken ct)
                {
                    return ValueTask.FromResult(request.Id.ToString());
                }
            }
            """;
        var scenario = await CodeFixScenario.InvalidRequestArgument(CodeFixTestWorkspace.Create(source), "request");

        // Act
        var codeActions = await scenario.GetCodeActions();

        // Assert
        codeActions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Missing_request_generates_handler_file_from_block_scoped_namespace()
    {
        // Arrange
        const string source = """
            using SharedKernel.Mediator;

            namespace Demo
            {
                public sealed record MissingTour(int Id) : IQuery<string>;
            }
            """;
        var scenario = await CodeFixScenario.MissingHandler(CodeFixTestWorkspace.Create(source));

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        fix.DocumentText("MissingTourHandler.cs").ShouldContain("namespace Demo;", StringComparison.Ordinal);
        fix.DocumentText("MissingTourHandler.cs").ShouldContain("public sealed class MissingTourHandler", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Missing_request_generates_handler_file_when_global_usings_define_mediator_types()
    {
        // Arrange
        const string globalUsingsSource = """
            global using SharedKernel.Mediator;
            global using System.Threading;
            global using System.Threading.Tasks;
            """;
        const string source = """
            namespace Demo;

            public sealed record MissingTour(int Id) : IQuery<string>;
            """;
        var scenario = await CodeFixScenario.MissingHandler(CodeFixTestWorkspace.CreateWithGlobalUsings(source, globalUsingsSource));

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        fix.DocumentText("MissingTourHandler.cs").ShouldContain("namespace Demo;", StringComparison.Ordinal);
        fix.DocumentText("MissingTourHandler.cs").ShouldContain("public sealed class MissingTourHandler", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Missing_request_generates_handler_file_with_nullable_response_type()
    {
        // Arrange
        const string source = """
            using SharedKernel.Mediator;

            namespace Demo;

            public sealed record MissingTour(int Id) : IQuery<string?>;
            """;
        var scenario = await CodeFixScenario.MissingHandler(CodeFixTestWorkspace.CreateWithNullableEnabled(source));

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        fix.DocumentText("MissingTourHandler.cs").ShouldContain("IQueryHandler<global::Demo.MissingTour, string?>", StringComparison.Ordinal);
        fix.DocumentText("MissingTourHandler.cs").ShouldContain("ValueTask<string?>", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Missing_request_generates_irequest_handler_file()
    {
        // Arrange
        const string source = """
            using SharedKernel.Mediator;

            namespace Demo;

            public sealed record LookupTour(string Code) : IRequest<string>;
            """;
        var scenario = await CodeFixScenario.MissingHandler(CodeFixTestWorkspace.Create(source));

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        fix.ShouldGenerateHandler("LookupTourHandler", "IRequestHandler<global::Demo.LookupTour, string>", "string");
    }

    [Fact]
    public async Task Missing_request_generates_icommand_response_handler_file()
    {
        // Arrange
        const string source = """
            using SharedKernel.Mediator;

            namespace Demo;

            public sealed record CreateTour(string Name) : ICommand<int>;
            """;
        var scenario = await CodeFixScenario.MissingHandler(CodeFixTestWorkspace.Create(source));

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        fix.ShouldGenerateHandler("CreateTourHandler", "ICommandHandler<global::Demo.CreateTour, int>", "int");
    }

    [Fact]
    public async Task Missing_request_generates_icommand_handler_file()
    {
        // Arrange
        const string source = """
            using SharedKernel.Mediator;

            namespace Demo;

            public sealed record ArchiveTour(int Id) : ICommand;
            """;
        var scenario = await CodeFixScenario.MissingHandler(CodeFixTestWorkspace.Create(source));

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        fix.ShouldGenerateHandler("ArchiveTourHandler", "ICommandHandler<global::Demo.ArchiveTour>", "global::SharedKernel.Mediator.Unit");
    }

    [Fact]
    public async Task Missing_request_does_not_generate_handler_when_a_handler_already_exists()
    {
        // Arrange
        const string source = """
            using SharedKernel.Mediator;

            namespace Demo;

            public sealed record ExistingTour(int Id) : IQuery<string>;

            public sealed class ExistingTourHandler : IQueryHandler<ExistingTour, string>
            {
                public ValueTask<string> Handle(ExistingTour request, CancellationToken ct)
                {
                    return ValueTask.FromResult(request.Id.ToString());
                }
            }
            """;
        var scenario = await CodeFixScenario.Reported(CodeFixTestWorkspace.Create(source), MediatorDiagnosticIds.MissingHandler, "ExistingTour");

        // Act
        var codeActions = await scenario.GetCodeActions();

        // Assert
        codeActions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Explicit_interface_handler_in_block_scoped_namespace_adds_public_forwarding_handle_method()
    {
        // Arrange
        const string source = """
            using SharedKernel.Mediator;

            namespace Demo
            {
                public sealed record LookupTour(string Code) : IQuery<string>;

                public sealed class ExplicitLookupTourHandler : IQueryHandler<LookupTour, string>
                {
                    ValueTask<string> IQueryHandler<LookupTour, string>.Handle(LookupTour request, CancellationToken ct)
                    {
                        return ValueTask.FromResult(request.Code);
                    }
                }
            }
            """;
        var scenario = await CodeFixScenario.InvalidHandlerSignature(CodeFixTestWorkspace.Create(source));

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        fix.ShouldForwardToExplicitHandle("string", "global::Demo.LookupTour", "IQueryHandler<global::Demo.LookupTour, string>");
    }

    [Fact]
    public async Task Forwarding_handle_method_ends_its_lines_as_the_document_does()
    {
        // Arrange
        const string source = """
            using SharedKernel.Mediator;

            namespace Demo;

            public sealed record LookupTour(string Code) : IQuery<string>;

            public sealed class ExplicitLookupTourHandler : IQueryHandler<LookupTour, string>
            {
                ValueTask<string> IQueryHandler<LookupTour, string>.Handle(LookupTour request, CancellationToken ct)
                {
                    return ValueTask.FromResult(request.Code);
                }
            }
            """;
        var windowsSource = source.ReplaceLineEndings("\r\n");
        var scenario = await CodeFixScenario.InvalidHandlerSignature(CodeFixTestWorkspace.Create(windowsSource));

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        fix.UpdatedText.ShouldContain(
            "global::System.Threading.CancellationToken ct)\r\n{\r\n",
            userMessage: "the handler's document ends every line with a carriage return and a line feed");
    }

    [Fact]
    public async Task Explicit_interface_handler_with_global_usings_adds_public_forwarding_handle_method()
    {
        // Arrange
        const string globalUsingsSource = """
            global using SharedKernel.Mediator;
            global using System.Threading;
            global using System.Threading.Tasks;
            """;
        const string source = """
            namespace Demo;

            public sealed record LookupTour(string Code) : IQuery<string>;

            public sealed class ExplicitLookupTourHandler : IQueryHandler<LookupTour, string>
            {
                ValueTask<string> IQueryHandler<LookupTour, string>.Handle(LookupTour request, CancellationToken ct)
                {
                    return ValueTask.FromResult(request.Code);
                }
            }
            """;
        var scenario = await CodeFixScenario.InvalidHandlerSignature(CodeFixTestWorkspace.CreateWithGlobalUsings(source, globalUsingsSource));

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        fix.ShouldForwardToExplicitHandle("string", "global::Demo.LookupTour", "IQueryHandler<global::Demo.LookupTour, string>");
    }

    [Fact]
    public async Task Explicit_interface_handler_with_nullable_response_type_adds_public_forwarding_handle_method()
    {
        // Arrange
        const string source = """
            using SharedKernel.Mediator;

            namespace Demo;

            public sealed record LookupTour(string Code) : IQuery<string?>;

            public sealed class ExplicitLookupTourHandler : IQueryHandler<LookupTour, string?>
            {
                ValueTask<string?> IQueryHandler<LookupTour, string?>.Handle(LookupTour request, CancellationToken ct)
                {
                    return ValueTask.FromResult<string?>(request.Code);
                }
            }
            """;
        var scenario = await CodeFixScenario.InvalidHandlerSignature(CodeFixTestWorkspace.CreateWithNullableEnabled(source));

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        fix.ShouldForwardToExplicitHandle("string?", "global::Demo.LookupTour", "IQueryHandler<global::Demo.LookupTour, string?>");
    }

    [Fact]
    public async Task Missing_request_interface_in_block_scoped_namespace_adds_irequest_response_type()
    {
        // Arrange
        const string source = """
            using SharedKernel.Mediator;

            namespace Demo
            {
                public sealed record MissingTour(int Id);

                public sealed class TourFacade(ISender sender)
                {
                    public ValueTask<string> Load(CancellationToken ct)
                    {
                        return sender.Send<string>(new MissingTour(42), ct);
                    }
                }
            }
            """;
        var scenario = await CodeFixScenario.InvalidRequestArgument(CodeFixTestWorkspace.Create(source), "MissingTour(42)");

        // Act
        var fix = await scenario.ApplyFix(CodeFixTitles.AddRequestInterface("IRequest<string>"));

        // Assert
        fix.ShouldDeclareRequest("MissingTour(int Id)", "IRequest<string>");
    }

    [Fact]
    public async Task Missing_request_interface_with_global_usings_adds_irequest_response_type()
    {
        // Arrange
        const string globalUsingsSource = """
            global using SharedKernel.Mediator;
            global using System.Threading;
            global using System.Threading.Tasks;
            """;
        const string source = """
            namespace Demo;

            public sealed record MissingTour(int Id);

            public sealed class TourFacade(ISender sender)
            {
                public ValueTask<string> Load(CancellationToken ct)
                {
                    return sender.Send<string>(new MissingTour(42), ct);
                }
            }
            """;
        var scenario = await CodeFixScenario.InvalidRequestArgument(CodeFixTestWorkspace.CreateWithGlobalUsings(source, globalUsingsSource), "MissingTour(42)");

        // Act
        var fix = await scenario.ApplyFix(CodeFixTitles.AddRequestInterface("IRequest<string>"));

        // Assert
        fix.ShouldDeclareRequest("MissingTour(int Id)", "IRequest<string>");
    }

    [Fact]
    public async Task Missing_request_interface_with_nullable_response_type_adds_irequest_response_type()
    {
        // Arrange
        const string source = """
            using SharedKernel.Mediator;

            namespace Demo;

            public sealed record MissingTour(int Id);

            public sealed class TourFacade(ISender sender)
            {
                public ValueTask<string?> Load(CancellationToken ct)
                {
                    return sender.Send<string?>(new MissingTour(42), ct);
                }
            }
            """;
        var scenario = await CodeFixScenario.InvalidRequestArgument(CodeFixTestWorkspace.CreateWithNullableEnabled(source), "MissingTour(42)");

        // Act
        var fix = await scenario.ApplyFix(CodeFixTitles.AddRequestInterface("IRequest<string?>"));

        // Assert
        fix.ShouldDeclareRequest("MissingTour(int Id)", "IRequest<string?>");
    }

    [Fact]
    public async Task Explicit_interface_request_handler_adds_public_forwarding_handle_method()
    {
        // Arrange
        const string source = """
            using SharedKernel.Mediator;

            namespace Demo;

            public sealed record LookupTour(string Code) : IRequest<string>;

            public sealed class ExplicitLookupTourHandler : IRequestHandler<LookupTour, string>
            {
                ValueTask<string> IRequestHandler<LookupTour, string>.Handle(LookupTour request, CancellationToken ct)
                {
                    return ValueTask.FromResult(request.Code);
                }
            }
            """;
        var scenario = await CodeFixScenario.InvalidHandlerSignature(CodeFixTestWorkspace.Create(source));

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        fix.ShouldForwardToExplicitHandle("string", "global::Demo.LookupTour", "IRequestHandler<global::Demo.LookupTour, string>");
    }

    [Fact]
    public async Task Explicit_interface_command_handler_adds_public_forwarding_handle_method()
    {
        // Arrange
        const string source = """
            using SharedKernel.Mediator;

            namespace Demo;

            public sealed record ArchiveTour(int Id) : ICommand;

            public sealed class ArchiveTourHandler : ICommandHandler<ArchiveTour>
            {
                ValueTask<Unit> ICommandHandler<ArchiveTour>.Handle(ArchiveTour request, CancellationToken ct)
                {
                    return ValueTask.FromResult(Unit.Value);
                }
            }
            """;
        var scenario = await CodeFixScenario.InvalidHandlerSignature(CodeFixTestWorkspace.Create(source));

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        fix.ShouldForwardToExplicitHandle("global::SharedKernel.Mediator.Unit", "global::Demo.ArchiveTour", "ICommandHandler<global::Demo.ArchiveTour>");
    }

    [Fact]
    public async Task Explicit_interface_handler_does_not_register_when_a_public_handle_method_already_exists()
    {
        // Arrange
        const string source = """
            using SharedKernel.Mediator;

            namespace Demo;

            public sealed record LookupTour(string Code) : IQuery<string>;

            public sealed class ExplicitLookupTourHandler : IQueryHandler<LookupTour, string>
            {
                public ValueTask<string> Handle(LookupTour request, CancellationToken ct)
                {
                    return ValueTask.FromResult(request.Code);
                }

                ValueTask<string> IQueryHandler<LookupTour, string>.Handle(LookupTour request, CancellationToken ct)
                {
                    return Handle(request, ct);
                }
            }
            """;
        var scenario = await CodeFixScenario.Reported(CodeFixTestWorkspace.Create(source), MediatorDiagnosticIds.InvalidHandlerSignature, "ExplicitLookupTourHandler");

        // Act
        var codeActions = await scenario.GetCodeActions();

        // Assert
        codeActions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Explicit_interface_handler_adds_public_forwarding_handle_method()
    {
        // Arrange
        const string source = """
            using SharedKernel.Mediator;

            namespace Demo;

            public sealed record LookupTour(string Code) : IQuery<string>;

            public sealed class ExplicitLookupTourHandler : IQueryHandler<LookupTour, string>
            {
                ValueTask<string> IQueryHandler<LookupTour, string>.Handle(LookupTour request, CancellationToken ct)
                {
                    return ValueTask.FromResult(request.Code);
                }
            }
            """;
        var scenario = await CodeFixScenario.InvalidHandlerSignature(CodeFixTestWorkspace.Create(source));

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        fix.ShouldForwardToExplicitHandle("string", "global::Demo.LookupTour", "IQueryHandler<global::Demo.LookupTour, string>");
        fix.GeneratorDiagnostics.ShouldNotContain(static candidate => candidate.Id == MediatorDiagnosticIds.InvalidHandlerSignature);
        fix.GeneratorDiagnostics.ShouldNotContain(static candidate => candidate.Id == MediatorDiagnosticIds.MissingHandler);
    }

    [Fact]
    public async Task Inaccessible_module_handler_can_be_made_public()
    {
        // Arrange
        const string moduleSource = """
            using SharedKernel.Mediator;

            [assembly: MediatorModule]

            namespace ModuleA;

            public sealed record SearchTours(string Query) : IQuery<int>;

            internal sealed class SearchToursHandler : IQueryHandler<SearchTours, int>
            {
                public ValueTask<int> Handle(SearchTours request, CancellationToken ct) => ValueTask.FromResult(10);
            }
            """;
        const string primarySource = """
            using SharedKernel.Mediator;

            namespace Demo;

            public sealed record CreateTour(string Name) : ICommand<int>;

            public sealed class CreateTourHandler : ICommandHandler<CreateTour, int>
            {
                public ValueTask<int> Handle(CreateTour request, CancellationToken ct) => ValueTask.FromResult(42);
            }
            """;
        var scenario = await CodeFixScenario.InaccessibleRegistrationType(CodeFixTestWorkspace.CreateWithProjectReference(primarySource, moduleSource), "SearchToursHandler");

        // Act
        var fix = await scenario.ApplyFix(CodeFixTitles.MakeTypePublic);

        // Assert
        fix.DocumentText("Module.cs").ShouldContain("public sealed class SearchToursHandler", StringComparison.Ordinal);
        fix.GeneratorDiagnostics.ShouldNotContain(static candidate => candidate.Id == MediatorDiagnosticIds.InaccessibleRegistrationType);
        fix.GeneratedSource("SharedKernel.Mediator.Generated.DependencyInjection.g.cs").ShouldContain("services.AddScoped<global::ModuleA.SearchToursHandler>();", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Missing_CancellationToken_adds_parameter_to_public_handle_method()
    {
        // Arrange
        const string source = """
            using SharedKernel.Mediator;

            namespace Demo;

            public sealed record LookupTour(string Code) : IQuery<string>;

            public sealed class LookupTourHandler : IQueryHandler<LookupTour, string>
            {
                public ValueTask<string> Handle(LookupTour request)
                {
                    return ValueTask.FromResult(request.Code);
                }

                ValueTask<string> IQueryHandler<LookupTour, string>.Handle(LookupTour request, CancellationToken ct)
                {
                    return ValueTask.FromResult(request.Code);
                }
            }
            """;
        var scenario = await CodeFixScenario.Reported(CodeFixTestWorkspace.Create(source), MediatorDiagnosticIds.MissingCancellationToken, "Handle(LookupTour request)");

        // Act
        var fix = await scenario.ApplyFix(CodeFixTitles.AddCancellationTokenParameter);

        // Assert
        fix.UpdatedText.ShouldContain("public ValueTask<string> Handle(LookupTour request, global::System.Threading.CancellationToken ct)", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Missing_CancellationToken_forwarding_adds_ct_argument()
    {
        // Arrange
        const string source = """
            using SharedKernel.Mediator;

            namespace Demo;

            public sealed record LookupTour(string Code) : IQuery<string>;
            public sealed record SearchTour(string Code) : IQuery<string>;

            public sealed class LookupTourHandler(ISender sender) : IQueryHandler<LookupTour, string>
            {
                public async ValueTask<string> Handle(LookupTour request, CancellationToken ct)
                {
                    return await sender.Send(new SearchTour(request.Code));
                }
            }
            """;
        var scenario = await CodeFixScenario.MissingArgument(CodeFixTestWorkspace.Create(source), "sender.Send(new SearchTour(request.Code))");

        // Act
        var fix = await scenario.ApplyFix(CodeFixTitles.ForwardCancellationToken("ct"));

        // Assert
        fix.UpdatedText.ShouldContain("return await sender.Send(new SearchTour(request.Code), ct);", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Missing_enumeratorcancellation_adds_attribute_to_stream_handler()
    {
        // Arrange
        const string source = """
            using SharedKernel.Mediator;

            namespace Demo;

            public sealed record StreamTours(int Count) : IStreamRequest<string>;

            public sealed class StreamToursHandler : IStreamRequestHandler<StreamTours, string>
            {
                public async IAsyncEnumerable<string> Handle(StreamTours request, CancellationToken ct)
                {
                    await Task.Yield();
                    yield return request.Count.ToString();
                }
            }
            """;
        var scenario = await CodeFixScenario.Reported(CodeFixTestWorkspace.Create(source), MediatorDiagnosticIds.MissingEnumeratorCancellation, "CancellationToken ct");

        // Act
        var fix = await scenario.ApplyFix(CodeFixTitles.AddEnumeratorCancellation);

        // Assert
        fix.ShouldAnnotateEnumeratorCancellation("ct");
    }

    [Fact]
    public async Task Missing_enumeratorcancellation_adds_attribute_to_stream_pipeline()
    {
        // Arrange
        const string source = """
            using SharedKernel.Mediator;

            namespace Demo;

            public sealed record StreamTours(int Count) : IStreamRequest<string>;

            public sealed class StreamValidationBehavior : IStreamPipelineBehavior<StreamTours, string>
            {
                public async IAsyncEnumerable<string> Handle(StreamTours request, StreamHandlerContinuation<string> next, CancellationToken ct)
                {
                    await Task.Yield();
                    await foreach (var item in next())
                    {
                        yield return item;
                    }
                }
            }
            """;
        var scenario = await CodeFixScenario.Reported(CodeFixTestWorkspace.Create(source), MediatorDiagnosticIds.MissingEnumeratorCancellation, "CancellationToken ct");

        // Act
        var fix = await scenario.ApplyFix(CodeFixTitles.AddEnumeratorCancellation);

        // Assert
        fix.ShouldAnnotateEnumeratorCancellation("ct");
    }

    [Fact]
    public async Task Wrong_CancellationToken_forwarding_replaces_argument_with_ct()
    {
        // Arrange
        const string source = """
            using SharedKernel.Mediator;

            namespace Demo;

            public sealed record LookupTour(string Code) : IQuery<string>;
            public sealed record SearchTour(string Code) : IQuery<string>;

            public sealed class LookupTourHandler(ISender sender) : IQueryHandler<LookupTour, string>
            {
                public async ValueTask<string> Handle(LookupTour request, CancellationToken ct)
                {
                    return await sender.Send(new SearchTour(request.Code), CancellationToken.None);
                }
            }
            """;
        var scenario = await CodeFixScenario.Reported(CodeFixTestWorkspace.Create(source), MediatorDiagnosticIds.MissingCancellationForwarding, "CancellationToken.None");

        // Act
        var fix = await scenario.ApplyFix(CodeFixTitles.ForwardCancellationToken("ct"));

        // Assert
        fix.UpdatedText.ShouldContain("return await sender.Send(new SearchTour(request.Code), ct);", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Inaccessible_module_handler_is_not_granted_internals_visible_to_the_host()
    {
        // Arrange
        const string moduleSource = """
            using SharedKernel.Mediator;

            [assembly: MediatorModule]

            namespace ModuleA;

            public sealed record SearchTours(string Query) : IQuery<int>;

            internal sealed class SearchToursHandler : IQueryHandler<SearchTours, int>
            {
                public ValueTask<int> Handle(SearchTours request, CancellationToken ct) => ValueTask.FromResult(10);
            }
            """;
        const string primarySource = """
            using SharedKernel.Mediator;

            namespace Demo;

            public sealed record CreateTour(string Name) : ICommand<int>;

            public sealed class CreateTourHandler : ICommandHandler<CreateTour, int>
            {
                public ValueTask<int> Handle(CreateTour request, CancellationToken ct) => ValueTask.FromResult(42);
            }
            """;
        var scenario = await CodeFixScenario.InaccessibleRegistrationType(CodeFixTestWorkspace.CreateWithProjectReference(primarySource, moduleSource), "SearchToursHandler");

        // Act
        var offeredActions = await scenario.GetCodeActions();

        // Assert
        offeredActions.ShouldNotContain(static candidate => candidate.Title.Contains("InternalsVisibleTo", StringComparison.Ordinal));
        offeredActions.ShouldContain(static candidate => string.Equals(candidate.Title, CodeFixTitles.MakeTypePublic, StringComparison.Ordinal));
    }

    [Fact]
    public async Task Unmarked_module_can_add_mediator_module_assembly_attribute()
    {
        // Arrange
        const string moduleSource = """
            using SharedKernel.Mediator;

            namespace ModuleA;

            public sealed record SearchTours(string Query) : IQuery<int>;

            public sealed class SearchToursHandler : IQueryHandler<SearchTours, int>
            {
                public ValueTask<int> Handle(SearchTours request, CancellationToken ct) => ValueTask.FromResult(10);
            }
            """;
        const string primarySource = """
            using SharedKernel.Mediator;

            namespace Demo;

            public sealed record CreateTour(string Name) : ICommand<int>;

            public sealed class CreateTourHandler : ICommandHandler<CreateTour, int>
            {
                public ValueTask<int> Handle(CreateTour request, CancellationToken ct) => ValueTask.FromResult(42);
            }
            """;
        var scenario = await CodeFixScenario.MissingModuleMarker(CodeFixTestWorkspace.CreateWithProjectReference(primarySource, moduleSource), "SearchTours");

        // Act
        var fix = await scenario.ApplyFix(CodeFixTitles.AddMediatorModuleAttribute);

        // Assert
        fix.DocumentText("MediatorModuleAssemblyInfo.cs").ShouldContain("[assembly: global::SharedKernel.Mediator.MediatorModuleAttribute]", StringComparison.Ordinal);
        fix.GeneratorDiagnostics.ShouldNotContain(static candidate => candidate.Id == MediatorDiagnosticIds.MissingModuleMarker);
        fix.GeneratedSource("SharedKernel.Mediator.Generated.DependencyInjection.g.cs").ShouldContain("services.AddScoped<global::ModuleA.SearchToursHandler>();", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Missing_CancellationToken_forwarding_title_uses_actual_parameter_name()
    {
        // Arrange
        const string source = """
            using SharedKernel.Mediator;

            namespace Demo;

            public sealed record LookupTour(string Code) : IQuery<string>;
            public sealed record SearchTour(string Code) : IQuery<string>;

            public sealed class LookupTourHandler(ISender sender) : IQueryHandler<LookupTour, string>
            {
                public async ValueTask<string> Handle(LookupTour request, CancellationToken cancellationToken)
                {
                    return await sender.Send(new SearchTour(request.Code));
                }
            }
            """;
        var scenario = await CodeFixScenario.MissingArgument(CodeFixTestWorkspace.Create(source), "sender.Send(new SearchTour(request.Code))");

        // Act
        var fix = await scenario.ApplyFix(CodeFixTitles.ForwardCancellationToken("cancellationToken"));

        // Assert
        fix.UpdatedText.ShouldContain("return await sender.Send(new SearchTour(request.Code), cancellationToken);", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Missing_CancellationToken_forwarding_does_not_register_when_no_CancellationToken_in_scope()
    {
        // Arrange
        const string source = """
            using SharedKernel.Mediator;

            namespace Demo;

            public sealed record LookupTour(string Code) : IQuery<string>;
            public sealed record SearchTour(string Code) : IQuery<string>;

            public sealed class LookupTourHandler(ISender sender) : IQueryHandler<LookupTour, string>
            {
                public async ValueTask<string> Handle(LookupTour request, CancellationToken ct)
                {
                    return await CallInner();
                }

                private async ValueTask<string> CallInner()
                {
                    return await sender.Send(new SearchTour("x"));
                }
            }
            """;
        var scenario = await CodeFixScenario.MissingArgument(CodeFixTestWorkspace.Create(source), "sender.Send(new SearchTour(\"x\"))");

        // Act
        var codeActions = await scenario.GetCodeActions();

        // Assert
        codeActions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Missing_enumeratorcancellation_adds_attribute_with_non_ct_parameter_name()
    {
        // Arrange
        const string source = """
            using SharedKernel.Mediator;

            namespace Demo;

            public sealed record StreamTours(int Count) : IStreamRequest<string>;

            public sealed class StreamToursHandler : IStreamRequestHandler<StreamTours, string>
            {
                public async IAsyncEnumerable<string> Handle(StreamTours request, CancellationToken cancellationToken)
                {
                    await Task.Yield();
                    yield return request.Count.ToString();
                }
            }
            """;
        var scenario = await CodeFixScenario.Reported(CodeFixTestWorkspace.Create(source), MediatorDiagnosticIds.MissingEnumeratorCancellation, "CancellationToken cancellationToken");

        // Act
        var fix = await scenario.ApplyFix(CodeFixTitles.AddEnumeratorCancellation);

        // Assert
        fix.ShouldAnnotateEnumeratorCancellation("cancellationToken");
    }

    [Fact]
    public async Task Missing_CancellationToken_adds_parameter_to_void_command_handler()
    {
        // Arrange
        const string source = """
            using SharedKernel.Mediator;

            namespace Demo;

            public sealed record ArchiveTour(string Code) : ICommand;

            public sealed class ArchiveTourHandler : ICommandHandler<ArchiveTour>
            {
                public ValueTask<Unit> Handle(ArchiveTour request)
                {
                    return ValueTask.FromResult(Unit.Value);
                }

                ValueTask<Unit> ICommandHandler<ArchiveTour>.Handle(ArchiveTour request, CancellationToken ct)
                {
                    return ValueTask.FromResult(Unit.Value);
                }
            }
            """;
        var scenario = await CodeFixScenario.Reported(CodeFixTestWorkspace.Create(source), MediatorDiagnosticIds.MissingCancellationToken, "Handle(ArchiveTour request)");

        // Act
        var fix = await scenario.ApplyFix(CodeFixTitles.AddCancellationTokenParameter);

        // Assert
        fix.UpdatedText.ShouldContain("public ValueTask<Unit> Handle(ArchiveTour request, global::System.Threading.CancellationToken ct)", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Missing_CancellationToken_does_not_register_when_method_name_is_not_handle()
    {
        // Arrange
        const string source = """
            using SharedKernel.Mediator;

            namespace Demo;

            public sealed record ArchiveTour(string Code) : ICommand;

            public sealed class ArchiveTourHandler : ICommandHandler<ArchiveTour>
            {
                public ValueTask<Unit> Execute(ArchiveTour request)
                {
                    return ValueTask.FromResult(Unit.Value);
                }

                ValueTask<Unit> ICommandHandler<ArchiveTour>.Handle(ArchiveTour request, CancellationToken ct)
                {
                    return Execute(request);
                }
            }
            """;
        var scenario = await CodeFixScenario.Reported(CodeFixTestWorkspace.Create(source), MediatorDiagnosticIds.MissingCancellationToken, "Execute(ArchiveTour request)");

        // Act
        var codeActions = await scenario.GetCodeActions();

        // Assert
        codeActions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Missing_CancellationToken_forwarding_adds_ct_argument_for_publish()
    {
        // Arrange
        const string source = """
            using SharedKernel.Mediator;

            namespace Demo;

            public sealed record ArchiveTour(string Code) : ICommand;
            public sealed record TourArchived(string Code) : INotification;

            public sealed class ArchiveTourHandler(IPublisher publisher) : ICommandHandler<ArchiveTour>
            {
                public async ValueTask<Unit> Handle(ArchiveTour request, CancellationToken ct)
                {
                    await publisher.Publish(new TourArchived(request.Code));
                    return Unit.Value;
                }
            }
            """;
        var scenario = await CodeFixScenario.MissingArgument(CodeFixTestWorkspace.Create(source), "publisher.Publish(new TourArchived(request.Code))");

        // Act
        var fix = await scenario.ApplyFix(CodeFixTitles.ForwardCancellationToken("ct"));

        // Assert
        fix.UpdatedText.ShouldContain("await publisher.Publish(new TourArchived(request.Code), ct);", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Missing_request_interface_does_not_register_when_request_implements_icommand_of_response()
    {
        // Arrange
        const string source = """
            using SharedKernel.Mediator;

            namespace Demo;

            public sealed record CreateTour(string Name) : ICommand<int>;

            public sealed class TourFacade(ISender sender)
            {
                public ValueTask<int> Create(CancellationToken ct)
                {
                    return sender.Send<int>(new CreateTour("Rome"), ct);
                }
            }
            """;
        var scenario = await CodeFixScenario.InvalidRequestArgument(CodeFixTestWorkspace.Create(source), "CreateTour(\"Rome\")");

        // Act
        var codeActions = await scenario.GetCodeActions();

        // Assert
        codeActions.ShouldBeEmpty();
    }
}
