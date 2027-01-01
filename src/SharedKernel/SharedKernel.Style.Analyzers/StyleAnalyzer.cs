using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;
using SharedKernel.Analyzers;

namespace SharedKernel.Style.Analyzers;

/// <summary>
/// Reports diagnostics for repository-specific style rules.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed partial class StyleAnalyzer : DiagnosticAnalyzer
{
    private const string AsyncSuffix = "Async";
    private const string CancellationTokenParameterName = "ct";
    private const string OperationCanceledExceptionTypeName = "OperationCanceledException";
    private const string ShouldHandleAsFailureMethodName = "ShouldHandleAsFailure";
    private const string LoggerExtensionsTypeName = "Microsoft.Extensions.Logging.LoggerExtensions";
    private const string LoggerInterfaceTypeName = "Microsoft.Extensions.Logging.ILogger";
    private const string DomainEventSuffix = "DomainEvent";
    private static readonly ImmutableArray<string> GenericTypeNameSuffixes = ["Gereric", "Generic", "OfT"];
    private static readonly ImmutableHashSet<string> DirectLoggerExtensionMethodNames = ImmutableHashSet.Create(
        StringComparer.Ordinal,
        "LogTrace",
        "LogDebug",
        "LogInformation",
        "LogWarning",
        "LogError",
        "LogCritical");
    private static readonly DiagnosticDescriptor AsyncSuffixRule = new(
        StyleDiagnosticIds.AsyncSuffix,
        title: "Method name should not end with Async",
        messageFormat: "Method '{0}' should be named '{1}' to follow repository async naming conventions",
        category: "Style",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Repository coding rules prohibit the Async suffix on method names unless an inherited contract requires that name.",
        helpLinkUri: "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Style.Analyzers/README.md#skstyle001");
    private static readonly DiagnosticDescriptor CancellationTokenParameterNameRule = new(
        StyleDiagnosticIds.CancellationTokenParameterName,
        title: "CancellationToken parameters should be named ct",
        messageFormat: "CancellationToken parameter '{0}' should be named 'ct'",
        category: "Style",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Repository coding rules standardize CancellationToken parameter names on the short form 'ct'.",
        helpLinkUri: "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Style.Analyzers/README.md#skstyle002");
    private static readonly DiagnosticDescriptor CancellationTokenDefaultValueRule = new(
        StyleDiagnosticIds.CancellationTokenDefaultValue,
        title: "CancellationToken parameters should not declare default values",
        messageFormat: "CancellationToken parameter '{0}' should not declare a default value",
        category: "Style",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Repository coding rules require callers to pass cancellation tokens explicitly instead of relying on optional default token parameters.",
        helpLinkUri: "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Style.Analyzers/README.md#skstyle003");
    private static readonly DiagnosticDescriptor MultipleTopLevelTypesPerFileRule = new(
        StyleDiagnosticIds.MultipleTopLevelTypesPerFile,
        title: "Source files should not declare more than one top-level type",
        messageFormat: "Source file '{0}' declares multiple top-level types; move '{1}' into its own file",
        category: "Style",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Repository coding rules prefer one top-level type per file for new or significantly refactored C# code.",
        helpLinkUri: "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Style.Analyzers/README.md#skstyle004");
    private static readonly DiagnosticDescriptor GenericTypeNameSuffixRule = new(
        StyleDiagnosticIds.GenericTypeNameSuffix,
        title: "Generic type names should not include generic suffixes",
        messageFormat: "Generic type '{0}' should be named '{1}' because generic arity is already part of the type identity",
        category: "Style",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Generic type names should use the same noun phrase as non-generic variants; suffixes such as Generic, Gereric, or OfT repeat information already carried by type parameters.",
        helpLinkUri: "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Style.Analyzers/README.md#skstyle005");
    private static readonly DiagnosticDescriptor BroadOperationCanceledExceptionFilterRule = new(
        StyleDiagnosticIds.BroadOperationCanceledExceptionFilter,
        title: "Catch filters should preserve unexpected OperationCanceledException telemetry",
        messageFormat: "Catch filter for '{0}' should use ShouldHandleAsFailure(ct) so only cooperative cancellation is excluded",
        category: "Style",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Catch filters must not exclude every OperationCanceledException from error handling; only cancellation tied to the operation token is cooperative.",
        helpLinkUri: "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Style.Analyzers/README.md#skstyle006");
    private static readonly DiagnosticDescriptor NonSourceGeneratedLoggingRule = new(
        StyleDiagnosticIds.NonSourceGeneratedLogging,
        title: "Production logging should use source-generated LoggerMessage methods",
        messageFormat: "Logger call '{0}' should be replaced with a source-generated LoggerMessage method or documented exception",
        category: "Style",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Repository observability rules require stable source-generated logging contracts for production logging.",
        helpLinkUri: "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Style.Analyzers/README.md#skstyle007");
    private static readonly DiagnosticDescriptor DomainEventSuffixRule = new(
        StyleDiagnosticIds.DomainEventSuffix,
        title: "Domain event types should end with DomainEvent",
        messageFormat: "Domain event type '{0}' should end with 'DomainEvent'",
        category: "Style",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Repository domain rules require IDomainEvent implementations to use the DomainEvent suffix for clear ubiquitous language.",
        helpLinkUri: "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Style.Analyzers/README.md#skstyle008");
    private static readonly DiagnosticDescriptor SuccessOnlyResultMethodRule = new(
        StyleDiagnosticIds.SuccessOnlyResultMethod,
        title: "Result-returning methods should be able to return a failure Result",
        messageFormat: "Method '{0}' cannot return a failure Result and should not return Result",
        category: "Style",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Methods returning SharedKernel.Results.Result should be able to return a failure Result; use a non-Result return type when every reachable return is successful.",
        helpLinkUri: "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Style.Analyzers/README.md#skstyle009");
    private static readonly DiagnosticDescriptor OptionalResultMethodRule = new(
        StyleDiagnosticIds.OptionalResultMethod,
        title: "Result-returning methods should use Option for not-found outcomes",
        messageFormat: "Method '{0}' returns only OK or not-found Results and should return Option<T>",
        category: "Style",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Methods returning Result<T> should use Option<T> when every reachable return is either OK or not found.",
        helpLinkUri: "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Style.Analyzers/README.md#skstyle010");
    private static readonly DiagnosticDescriptor UnboundedWholeReadRule = new(
        StyleDiagnosticIds.UnboundedWholeRead,
        title: "Review whole-input reads in size-sensitive code",
        messageFormat: "Review '{0}': enforce an input-size limit during reading or document an already bounded source",
        category: "IO",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true,
        description: "Whole-input reads can allocate in proportion to external input. Enable this rule in size-sensitive production scopes and document verified bounds using normal diagnostic suppressions.",
        helpLinkUri: "https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Style.Analyzers/README.md#skstyle011");

    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } =
        ImmutableArray.Create(
            CurrentTimeRule,
            AsyncSuffixRule,
            CancellationTokenParameterNameRule,
            CancellationTokenDefaultValueRule,
            MultipleTopLevelTypesPerFileRule,
            GenericTypeNameSuffixRule,
            BroadOperationCanceledExceptionFilterRule,
            NonSourceGeneratedLoggingRule,
            DomainEventSuffixRule,
            IntegrationEventSuffixRule,
            SuccessOnlyResultMethodRule,
            OptionalResultMethodRule,
            UnboundedWholeReadRule,
            CaseInsensitiveJsonContextRule,
            FileNameRule,
            MemberDocumentationRule,
            ExceptionDocumentationAnalysis.Rule,
            GuardedResultProjectionRule,
            GovernedLiteralAnalysis.LiteralRule,
            GovernedLiteralAnalysis.CatalogRule,
            DelayAnalysis.Rule,
            BlockingWaitAnalysis.Rule,
            ExceptionMessageMatchAnalysis.Rule,
            InternalsVisibleToAnalysis.Rule, InternalMemberAnalysis.Rule, AwaitMemberAccessAnalysis.Rule).AddRange(JustificationRules.Descriptors);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        if (context is null)
        {
            throw new ArgumentNullException(nameof(context));
        }

        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.Analyze | GeneratedCodeAnalysisFlags.ReportDiagnostics);
        context.EnableConcurrentExecution();
        context.RegisterOperationAction(AnalyzeCurrentTime, OperationKind.PropertyReference);
        context.RegisterCompilationStartAction(InitializeCompilation);
        context.RegisterCompilationStartAction(DelayAnalysis.Initialize);
        context.RegisterCompilationStartAction(BlockingWaitAnalysis.Initialize);
        context.RegisterCompilationStartAction(ExceptionMessageMatchAnalysis.Initialize);
        context.RegisterCompilationAction(InternalsVisibleToAnalysis.Analyze);
        context.RegisterSyntaxNodeAction(
            AwaitMemberAccessAnalysis.Analyze,
            SyntaxKind.SimpleMemberAccessExpression,
            SyntaxKind.ElementAccessExpression,
            SyntaxKind.ConditionalAccessExpression);
        context.RegisterSyntaxNodeAction(
            InternalMemberAnalysis.Analyze,
            SyntaxKind.MethodDeclaration,
            SyntaxKind.ConstructorDeclaration,
            SyntaxKind.PropertyDeclaration,
            SyntaxKind.IndexerDeclaration,
            SyntaxKind.FieldDeclaration,
            SyntaxKind.EventDeclaration,
            SyntaxKind.EventFieldDeclaration,
            SyntaxKind.GetAccessorDeclaration,
            SyntaxKind.SetAccessorDeclaration,
            SyntaxKind.InitAccessorDeclaration);
    }

    private static void InitializeCompilation(CompilationStartAnalysisContext context)
    {
        GovernedLiteralAnalysis.Initialize(context);
        var cancellationTokenType = context.Compilation.GetTypeByMetadataName("System.Threading.CancellationToken");
        var fileType = context.Compilation.GetTypeByMetadataName("System.IO.File");
        var textReaderType = context.Compilation.GetTypeByMetadataName("System.IO.TextReader");
        var stringReaderType = context.Compilation.GetTypeByMetadataName("System.IO.StringReader");
        var domainEventType = context.Compilation.GetTypeByMetadataName("SharedKernel.Domain.IDomainEvent");
        var resultType = context.Compilation.GetTypeByMetadataName("SharedKernel.Results.Result");
        var genericResultType = context.Compilation.GetTypeByMetadataName("SharedKernel.Results.Result`1");
        var taskOfTType = context.Compilation.GetTypeByMetadataName("System.Threading.Tasks.Task`1");
        var valueTaskOfTType = context.Compilation.GetTypeByMetadataName("System.Threading.Tasks.ValueTask`1");

        context.RegisterSymbolAction(
            symbolContext =>
            {
                var sourceLocation = symbolContext.Symbol.Locations.FirstOrDefault(static location => location.IsInSource);
                AnalyzeMethod(
                    symbolContext,
                    StyleAnalyzerConfigOptions.Parse(
                        symbolContext.Options.AnalyzerConfigOptionsProvider,
                        sourceLocation?.SourceTree));
            },
            SymbolKind.Method);

        context.RegisterSyntaxTreeAction(AnalyzeSyntaxTree);
        context.RegisterSyntaxTreeAction(AnalyzeFileName);
        context.RegisterSymbolAction(AnalyzeMemberDocumentation, SymbolKind.NamedType, SymbolKind.Method, SymbolKind.Property, SymbolKind.Field, SymbolKind.Event);
        ExceptionDocumentationAnalysis.Initialize(context);

        RegisterNamedTypeRules(context, domainEventType);

        var serializerContextType = context.Compilation.GetTypeByMetadataName("System.Text.Json.Serialization.JsonSerializerContext");
        var jsonOptionsAttributeType = context.Compilation.GetTypeByMetadataName("System.Text.Json.Serialization.JsonSourceGenerationOptionsAttribute");
        if (serializerContextType is not null && jsonOptionsAttributeType is not null)
        {
            context.RegisterSymbolAction(
                symbolContext => AnalyzeJsonContext(symbolContext, serializerContextType, jsonOptionsAttributeType),
                SymbolKind.NamedType);
        }

        context.RegisterSyntaxNodeAction(
            AnalyzeCatchFilter,
            SyntaxKind.CatchFilterClause);

        JustificationRules.Initialize(context);

        var testCode = new Lazy<bool>(() => TestCode.DeclaresTests(context.Compilation));
        context.RegisterSyntaxNodeAction(syntaxContext => AnalyzeLoggerInvocation(syntaxContext, testCode), SyntaxKind.InvocationExpression);

        context.RegisterSyntaxNodeAction(
            syntaxContext => AnalyzeUnboundedIoInvocation(syntaxContext, fileType, textReaderType, stringReaderType, testCode),
            SyntaxKind.InvocationExpression);

        if (resultType is not null)
        {
            context.RegisterOperationBlockAction(operationContext => AnalyzeSuccessOnlyResultMethod(
                operationContext,
                resultType,
                genericResultType,
                taskOfTType,
                valueTaskOfTType));
        }

        if (resultType is not null && genericResultType is not null)
        {
            context.RegisterOperationBlockAction(operationContext => AnalyzeOptionalResultMethod(operationContext, resultType, genericResultType));
            context.RegisterSyntaxNodeAction(AnalyzeGuardedResultProjection, SyntaxKind.IfStatement);
        }

        if (cancellationTokenType is null)
        {
            return;
        }

        context.RegisterSyntaxNodeAction(
            syntaxContext => AnalyzeParameter(syntaxContext, cancellationTokenType),
            SyntaxKind.Parameter);
    }

    private static void AnalyzeSuccessOnlyResultMethod(
        OperationBlockAnalysisContext context,
        INamedTypeSymbol resultFactoryType,
        INamedTypeSymbol? genericResultType,
        INamedTypeSymbol? taskOfTType,
        INamedTypeSymbol? valueTaskOfTType)
    {
        if (context.OwningSymbol is not IMethodSymbol
            {
                MethodKind: MethodKind.Ordinary,
            } method
            || !ReturnsResultOrAsyncResult(
                method,
                resultFactoryType,
                genericResultType,
                taskOfTType,
                valueTaskOfTType)
            || method.IsOverride
            || ImplementsInterfaceContract(method)
            || IsDefaultInterfaceBody(method)
            || BenchmarkCode.Contains(method))
        {
            return;
        }

        if (!TryGetReachableReturnValues(context, out var returnValues)
            || returnValues.IsDefaultOrEmpty
            || returnValues.Any(value => !IsSuccessResultExpression(value, resultFactoryType, genericResultType)))
        {
            return;
        }

        var location = method.Locations.FirstOrDefault(static candidate => candidate.IsInSource);
        if (location is null)
        {
            return;
        }

        context.ReportWrittenCode(Diagnostic.Create(
            SuccessOnlyResultMethodRule,
            location,
            method.Name));
    }

    private static bool ReturnsResultOrAsyncResult(
        IMethodSymbol method,
        INamedTypeSymbol resultFactoryType,
        INamedTypeSymbol? genericResultType,
        INamedTypeSymbol? taskOfTType,
        INamedTypeSymbol? valueTaskOfTType)
    {
        if (IsResultType(method.ReturnType, resultFactoryType, genericResultType))
        {
            return true;
        }

        return method.IsAsync
            && method.ReturnType is INamedTypeSymbol
            {
                TypeArguments.Length: 1,
            } asyncReturnType
            && IsResultType(asyncReturnType.TypeArguments[0], resultFactoryType, genericResultType)
            && (SymbolEqualityComparer.Default.Equals(asyncReturnType.OriginalDefinition, taskOfTType)
                || SymbolEqualityComparer.Default.Equals(asyncReturnType.OriginalDefinition, valueTaskOfTType));
    }

    private static bool IsResultType(
        ITypeSymbol type,
        INamedTypeSymbol resultFactoryType,
        INamedTypeSymbol? genericResultType)
    {
        return SymbolEqualityComparer.Default.Equals(type, resultFactoryType)
            || (genericResultType is not null
                && type is INamedTypeSymbol genericResultTypeSymbol
                && SymbolEqualityComparer.Default.Equals(genericResultTypeSymbol.OriginalDefinition, genericResultType));
    }

    private static void AnalyzeOptionalResultMethod(
        OperationBlockAnalysisContext context,
        INamedTypeSymbol resultFactoryType,
        INamedTypeSymbol genericResultType)
    {
        if (context.OwningSymbol is not IMethodSymbol
            {
                MethodKind: MethodKind.Ordinary,
                ReturnType: INamedTypeSymbol returnType,
            } method
            || !SymbolEqualityComparer.Default.Equals(returnType.OriginalDefinition, genericResultType)
            || method.IsOverride
            || ImplementsInterfaceContract(method)
            || !TryGetReachableReturnValues(context, out var returnValues)
            || returnValues.IsDefaultOrEmpty)
        {
            return;
        }

        var hasOk = false;
        var hasNotFound = false;
        foreach (var returnValue in returnValues)
        {
            if (!TryGetOptionalResultFactory(returnValue, resultFactoryType, genericResultType, out var isNotFound))
            {
                return;
            }

            hasOk |= !isNotFound;
            hasNotFound |= isNotFound;
        }

        if (!hasOk || !hasNotFound)
        {
            return;
        }

        var location = method.Locations.FirstOrDefault(static candidate => candidate.IsInSource);
        if (location is null)
        {
            return;
        }

        context.ReportWrittenCode(Diagnostic.Create(OptionalResultMethodRule, location, method.Name));
    }

    private static bool TryGetReachableReturnValues(
        OperationBlockAnalysisContext context,
        out ImmutableArray<IOperation> returnValues)
    {
        var returnValueBuilder = ImmutableArray.CreateBuilder<IOperation>();
        foreach (var operationBlock in context.OperationBlocks)
        {
            var methodBody = operationBlock as IMethodBodyOperation ?? operationBlock.Parent as IMethodBodyOperation;
            if (methodBody is null)
            {
                continue;
            }

            var controlFlowGraph = ControlFlowGraph.Create(methodBody, context.CancellationToken);
            Dictionary<CaptureId, IOperation[]>? capturedValues = null;
            foreach (var block in controlFlowGraph.Blocks.Where(static block => block.IsReachable))
            {
                if (block.FallThroughSuccessor is not { Semantics: ControlFlowBranchSemantics.Return }
                    || block.BranchValue is not { } branchValue)
                {
                    continue;
                }

                if (branchValue is not IFlowCaptureReferenceOperation captureReference)
                {
                    returnValueBuilder.Add(branchValue);
                    continue;
                }

                capturedValues ??= controlFlowGraph.Blocks
                    .Where(static candidate => candidate.IsReachable)
                    .SelectMany(static candidate => candidate.Operations.OfType<IFlowCaptureOperation>())
                    .GroupBy(static capture => capture.Id)
                    .ToDictionary(
                        static group => group.Key,
                        static group => group.Select(static capture => capture.Value).ToArray());
                if (!capturedValues.TryGetValue(captureReference.Id, out var capturedReturnValues))
                {
                    returnValues = default;
                    return false;
                }

                returnValueBuilder.AddRange(capturedReturnValues);
            }
        }

        returnValues = returnValueBuilder.ToImmutable();
        return true;
    }

    private static bool IsSuccessResultExpression(
        IOperation operation,
        INamedTypeSymbol resultFactoryType,
        INamedTypeSymbol? genericResultType)
    {
        return operation switch
        {
            IConversionOperation { Operand: { } operand } => IsSuccessResultExpression(operand, resultFactoryType, genericResultType),
            IConditionalOperation { WhenTrue: { } whenTrue, WhenFalse: { } whenFalse } =>
                IsSuccessResultExpression(whenTrue, resultFactoryType, genericResultType)
                && IsSuccessResultExpression(whenFalse, resultFactoryType, genericResultType),
            ISwitchExpressionOperation switchExpression => switchExpression.Arms.All(arm =>
                IsSuccessResultExpression(arm.Value, resultFactoryType, genericResultType)),
            IInvocationOperation
            {
                TargetMethod:
                {
                    IsStatic: true,
                    Name: "Ok" or "Created" or "NoContent" or "Accepted",
                } factoryMethod,
            } => SymbolEqualityComparer.Default.Equals(factoryMethod.ContainingType, resultFactoryType)
                && (SymbolEqualityComparer.Default.Equals(factoryMethod.ReturnType, resultFactoryType)
                    || (genericResultType is not null
                        && factoryMethod.ReturnType is INamedTypeSymbol genericReturnType
                        && SymbolEqualityComparer.Default.Equals(genericReturnType.OriginalDefinition, genericResultType))),
            _ => false,
        };
    }

    private static bool TryGetOptionalResultFactory(
        IOperation operation,
        INamedTypeSymbol resultFactoryType,
        INamedTypeSymbol genericResultType,
        out bool isNotFound)
    {
        if (operation is IConversionOperation { Operand: { } operand })
        {
            return TryGetOptionalResultFactory(operand, resultFactoryType, genericResultType, out isNotFound);
        }

        if (operation is not IInvocationOperation { TargetMethod: { } method }
            || !method.IsStatic
            || !SymbolEqualityComparer.Default.Equals(method.ContainingType, resultFactoryType)
            || method.ReturnType is not INamedTypeSymbol returnType
            || !SymbolEqualityComparer.Default.Equals(returnType.OriginalDefinition, genericResultType))
        {
            isNotFound = false;
            return false;
        }

        isNotFound = method.Name == "NotFound";
        return isNotFound || method.Name == "Ok";
    }

    private static void AnalyzeMethod(SymbolAnalysisContext context, StyleAnalyzerConfigOptions options)
    {
        if (context.Symbol is not IMethodSymbol method
            || method.MethodKind != MethodKind.Ordinary
            || method.AssociatedSymbol is not null
            || method.Name.Length <= AsyncSuffix.Length
            || !method.Name.EndsWith(AsyncSuffix, StringComparison.Ordinal))
        {
            return;
        }

        if (options.AllowAsyncSuffixOverrides && (method.IsOverride || OverridesAsyncContract(method)))
        {
            return;
        }

        if (options.AllowAsyncSuffixInterfaceImplementations && ImplementsInterfaceContract(method))
        {
            return;
        }

        var suggestedName = method.Name.Substring(0, method.Name.Length - AsyncSuffix.Length);
        if (string.IsNullOrWhiteSpace(suggestedName))
        {
            return;
        }

        context.ReportWrittenCode(
            Diagnostic.Create(
                AsyncSuffixRule,
                method.Locations.FirstOrDefault(),
                method.Name,
                suggestedName));
    }

    // A default interface body is the fallback that implementations override; the contract returns failures through them.
    private static bool IsDefaultInterfaceBody(IMethodSymbol method) =>
        method.ContainingType.TypeKind == TypeKind.Interface && !method.IsStatic && !method.IsSealed && method.DeclaredAccessibility != Accessibility.Private;

    private static bool ImplementsInterfaceContract(IMethodSymbol method)
    {
        if (method.ExplicitInterfaceImplementations.Length > 0)
        {
            return true;
        }

        return method.ContainingType.AllInterfaces
            .SelectMany(@interface => @interface.GetMembers(method.Name).OfType<IMethodSymbol>())
            .Any(interfaceMethod => SymbolEqualityComparer.Default.Equals(
                method.ContainingType.FindImplementationForInterfaceMember(interfaceMethod),
                method));
    }

    private static bool OverridesAsyncContract(IMethodSymbol method)
    {
        var overriddenMethod = method.OverriddenMethod;
        while (overriddenMethod is not null)
        {
            if (overriddenMethod.Name.EndsWith(AsyncSuffix, StringComparison.Ordinal))
            {
                return true;
            }

            overriddenMethod = overriddenMethod.OverriddenMethod;
        }

        return false;
    }

    private static bool IsDiscard(IParameterSymbol parameter)
    {
        return parameter.ContainingSymbol is IMethodSymbol { MethodKind: MethodKind.AnonymousFunction }
            && string.Equals(parameter.Name, "_", StringComparison.Ordinal);
    }

    private static bool IsContractFixedSignature(IParameterSymbol parameter)
    {
        return parameter.ContainingSymbol is IMethodSymbol
        {
            MethodKind: MethodKind.Ordinary or MethodKind.ExplicitInterfaceImplementation,
        } method
            && (method.IsOverride || ImplementsInterfaceContract(method));
    }

    // A positional parameter of a record is also the name of its property.
    private static bool NamesRecordProperty(ParameterSyntax parameter) => parameter.Parent?.Parent is RecordDeclarationSyntax;

    // Only one of several tokens can be named ct; the others say what they cancel.
    private static bool SharesSignatureWithNamedToken(IParameterSymbol parameter, INamedTypeSymbol cancellationTokenType)
    {
        return parameter.ContainingSymbol is IMethodSymbol method
            && method.Parameters.Any(other => string.Equals(other.Name, CancellationTokenParameterName, StringComparison.Ordinal)
                && SymbolEqualityComparer.Default.Equals(other.Type, cancellationTokenType));
    }

    private static void AnalyzeParameter(SyntaxNodeAnalysisContext context, INamedTypeSymbol cancellationTokenType)
    {
        if (context.Node is not ParameterSyntax parameterSyntax
            || context.SemanticModel.GetDeclaredSymbol(parameterSyntax, context.CancellationToken) is not IParameterSymbol parameter
            || !parameter.Locations.Any(static location => location.IsInSource)
            || !SymbolEqualityComparer.Default.Equals(parameter.Type, cancellationTokenType))
        {
            return;
        }

        if (IsContractFixedSignature(parameter))
        {
            return;
        }

        if (!string.Equals(parameter.Name, CancellationTokenParameterName, StringComparison.Ordinal)
            && !IsDiscard(parameter)
            && !NamesRecordProperty(parameterSyntax)
            && !SharesSignatureWithNamedToken(parameter, cancellationTokenType))
        {
            context.ReportWrittenCode(
                Diagnostic.Create(
                    CancellationTokenParameterNameRule,
                    parameter.Locations.First(),
                    parameter.Name));
        }

        // WHY: C# requires a default on every parameter after an optional one, and the token stays the last parameter.
        if (parameter.HasExplicitDefaultValue && !FollowsOptionalParameter(parameter))
        {
            context.ReportWrittenCode(
                Diagnostic.Create(
                    CancellationTokenDefaultValueRule,
                    parameter.Locations.First(),
                    parameter.Name));
        }
    }

    private static bool FollowsOptionalParameter(IParameterSymbol parameter) =>
        parameter.ContainingSymbol is IMethodSymbol method
        && method.Parameters.Any(other => other.Ordinal < parameter.Ordinal && other.HasExplicitDefaultValue);

    private static void RegisterNamedTypeRules(CompilationStartAnalysisContext context, INamedTypeSymbol? domainEventType)
    {
        var integrationEventType = context.Compilation.GetTypeByMetadataName(IntegrationEventTypeName);
        context.RegisterSymbolAction(
            symbolContext => AnalyzeNamedType(symbolContext, domainEventType, integrationEventType),
            SymbolKind.NamedType);
    }

    private static void AnalyzeNamedType(
        SymbolAnalysisContext context,
        INamedTypeSymbol? domainEventType,
        INamedTypeSymbol? integrationEventType)
    {
        if (context.Symbol is not INamedTypeSymbol type)
        {
            return;
        }

        AnalyzeDomainEventSuffix(context, type, domainEventType);
        AnalyzeIntegrationEventSuffix(context, type, integrationEventType);
        AnalyzeGenericTypeNameSuffix(context, type);
    }

    private static void AnalyzeDomainEventSuffix(
        SymbolAnalysisContext context,
        INamedTypeSymbol type,
        INamedTypeSymbol? domainEventType)
    {
        if (domainEventType is null
            || type.ContainingType is not null
            || type.TypeKind is not (TypeKind.Class or TypeKind.Struct)
            || type.Name.EndsWith(DomainEventSuffix, StringComparison.Ordinal)
            || type.Locations.FirstOrDefault(static location => location.IsInSource) is not { } location
            || !type.AllInterfaces.Any(candidate => SymbolEqualityComparer.Default.Equals(candidate, domainEventType)))
        {
            return;
        }

        context.ReportWrittenCode(Diagnostic.Create(
            DomainEventSuffixRule,
            location,
            type.Name));
    }

    private static void AnalyzeGenericTypeNameSuffix(SymbolAnalysisContext context, INamedTypeSymbol type)
    {
        if (type is not { Arity: > 0 }
            || type.ContainingType is not null
            || type.TypeKind is not (TypeKind.Class or TypeKind.Struct or TypeKind.Interface or TypeKind.Delegate)
            || type.Locations.FirstOrDefault(static location => location.IsInSource) is not { } location)
        {
            return;
        }

        var suffix = GenericTypeNameSuffixes.FirstOrDefault(suffix =>
            type.Name.Length > suffix.Length
            && type.Name.EndsWith(suffix, StringComparison.Ordinal));
        if (suffix is null)
        {
            return;
        }

        var suggestedName = type.Name.Substring(0, type.Name.Length - suffix.Length);
        if (string.IsNullOrWhiteSpace(suggestedName))
        {
            return;
        }

        context.ReportWrittenCode(Diagnostic.Create(
            GenericTypeNameSuffixRule,
            location,
            type.Name,
            suggestedName));
    }

    private static void AnalyzeSyntaxTree(SyntaxTreeAnalysisContext context)
    {
        if (context.Tree.GetRoot(context.CancellationToken) is not CompilationUnitSyntax root)
        {
            return;
        }

        var topLevelTypes = GetTopLevelTypes(root).ToArray();
        if (topLevelTypes.Length <= 1 || topLevelTypes.All(IsPartialType))
        {
            return;
        }

        var offendingType = topLevelTypes.Skip(1).FirstOrDefault(static type => !IsPartialType(type)) ?? topLevelTypes[1];
        var typeName = GetTypeName(offendingType);
        context.ReportWrittenCode(
            Diagnostic.Create(
                MultipleTopLevelTypesPerFileRule,
                offendingType.GetLocation(),
                Path.GetFileName(context.Tree.FilePath),
                typeName));
    }

    private static void AnalyzeCatchFilter(SyntaxNodeAnalysisContext context)
    {
        if (context.Node is not CatchFilterClauseSyntax filter
            || filter.Parent is not CatchClauseSyntax { Declaration.Identifier.ValueText: { Length: > 0 } exceptionName })
        {
            return;
        }

        if (ContainsShouldHandleAsFailure(filter.FilterExpression)
            || ContainsCooperativeCancellationGuard(filter.FilterExpression)
            || !ContainsBroadOperationCanceledExceptionExclusion(filter.FilterExpression))
        {
            return;
        }

        context.ReportWrittenCode(Diagnostic.Create(
            BroadOperationCanceledExceptionFilterRule,
            filter.FilterExpression.GetLocation(),
            exceptionName));
    }

    private static bool ContainsShouldHandleAsFailure(SyntaxNode node)
    {
        return node.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>().Any(static invocation =>
            string.Equals(GetInvocationName(invocation), ShouldHandleAsFailureMethodName, StringComparison.Ordinal));
    }

    private static bool ContainsCooperativeCancellationGuard(SyntaxNode node)
    {
        return node.DescendantNodesAndSelf().OfType<PrefixUnaryExpressionSyntax>().Any(static prefixUnary =>
            prefixUnary.IsKind(SyntaxKind.LogicalNotExpression)
            && prefixUnary.Operand is MemberAccessExpressionSyntax memberAccess
            && memberAccess.Expression is IdentifierNameSyntax { Identifier.ValueText: "ct" }
            && string.Equals(memberAccess.Name.Identifier.ValueText, nameof(CancellationToken.IsCancellationRequested), StringComparison.Ordinal));
    }

    private static bool ContainsBroadOperationCanceledExceptionExclusion(SyntaxNode node)
    {
        var expressionText = node.ToString();
        return expressionText.Contains(OperationCanceledExceptionTypeName, StringComparison.Ordinal)
            && (expressionText.Contains("is not", StringComparison.Ordinal)
                || expressionText.Contains("!", StringComparison.Ordinal));
    }

    private static void AnalyzeUnboundedIoInvocation(
        SyntaxNodeAnalysisContext context,
        INamedTypeSymbol? fileType,
        INamedTypeSymbol? textReaderType,
        INamedTypeSymbol? stringReaderType,
        Lazy<bool> testCode)
    {
        if (context.Node is not InvocationExpressionSyntax invocation
            || GetInvocationName(invocation) is not ("ReadToEnd" or "ReadToEndAsync" or "ReadAllText" or "ReadAllTextAsync" or "ReadAllBytes" or "ReadAllBytesAsync")
            || context.SemanticModel.GetSymbolInfo(invocation, context.CancellationToken).Symbol is not IMethodSymbol method)
        {
            return;
        }

        var wholeRead = fileType is { DeclaringSyntaxReferences.IsEmpty: true }
            && SymbolEqualityComparer.Default.Equals(method.ContainingType, fileType)
            && method.Name is "ReadAllText" or "ReadAllTextAsync" or "ReadAllBytes" or "ReadAllBytesAsync";
        if (method.Name is "ReadToEnd" or "ReadToEndAsync"
            && !SymbolEqualityComparer.Default.Equals(method.ContainingType, stringReaderType))
        {
            wholeRead = OverridesTextReader(method, textReaderType);
        }

        // WHY: a test reads files and streams that it wrote itself, so their size is known.
        if (wholeRead && !testCode.Value)
        {
            context.ReportWrittenCode(Diagnostic.Create(UnboundedWholeReadRule, invocation.GetLocation(), method.Name));
        }
    }

    private static bool OverridesTextReader(IMethodSymbol method, INamedTypeSymbol? textReaderType)
    {
        if (textReaderType is not { DeclaringSyntaxReferences.IsEmpty: true })
        {
            return false;
        }

        for (IMethodSymbol? candidate = method; candidate is not null; candidate = candidate.OverriddenMethod)
        {
            if (SymbolEqualityComparer.Default.Equals(candidate.ContainingType, textReaderType))
            {
                return true;
            }
        }

        return false;
    }

    private static void AnalyzeLoggerInvocation(SyntaxNodeAnalysisContext context, Lazy<bool> testCode)
    {
        // WHY: a test logs directly to drive the logging pipeline it checks, and its messages are not production logging.
        if (context.Node is not InvocationExpressionSyntax invocation
            || GetInvocationName(invocation) is not { Length: > 0 } invocationName
            || !IsDirectLoggerCall(context, invocation, invocationName)
            || testCode.Value)
        {
            return;
        }

        context.ReportWrittenCode(Diagnostic.Create(
            NonSourceGeneratedLoggingRule,
            invocation.GetLocation(),
            invocationName));
    }

    private static bool IsDirectLoggerCall(
        SyntaxNodeAnalysisContext context,
        InvocationExpressionSyntax invocation,
        string invocationName)
    {
        return DirectLoggerExtensionMethodNames.Contains(invocationName)
            ? IsLoggerExtensionsCall(context, invocation)
            : string.Equals(invocationName, "Log", StringComparison.Ordinal)
                && IsLoggerInterfaceCall(context, invocation);
    }

    private static bool IsLoggerExtensionsCall(SyntaxNodeAnalysisContext context, InvocationExpressionSyntax invocation)
    {
        return context.SemanticModel.GetSymbolInfo(invocation, context.CancellationToken).Symbol is IMethodSymbol method
            && string.Equals(method.ContainingType.ToDisplayString(), LoggerExtensionsTypeName, StringComparison.Ordinal);
    }

    private static bool IsLoggerInterfaceCall(SyntaxNodeAnalysisContext context, InvocationExpressionSyntax invocation)
    {
        return context.SemanticModel.GetSymbolInfo(invocation, context.CancellationToken).Symbol is IMethodSymbol method
            && string.Equals(method.ContainingType.ToDisplayString(), LoggerInterfaceTypeName, StringComparison.Ordinal);
    }

    private static IEnumerable<MemberDeclarationSyntax> GetTopLevelTypes(CompilationUnitSyntax compilationUnit)
    {
        foreach (var member in GetTopLevelTypes(compilationUnit.Members))
        {
            yield return member;
        }
    }

    private static IEnumerable<MemberDeclarationSyntax> GetTopLevelTypes(BaseNamespaceDeclarationSyntax @namespace)
    {
        foreach (var member in GetTopLevelTypes(@namespace.Members))
        {
            yield return member;
        }
    }

    private static IEnumerable<MemberDeclarationSyntax> GetTopLevelTypes(SyntaxList<MemberDeclarationSyntax> members)
    {
        foreach (var member in members)
        {
            if (member is BaseNamespaceDeclarationSyntax @namespace)
            {
                foreach (var namespacedMember in GetTopLevelTypes(@namespace))
                {
                    yield return namespacedMember;
                }

                continue;
            }

            if (IsTopLevelTypeDeclaration(member))
            {
                yield return member;
            }
        }
    }

    private static bool IsTopLevelTypeDeclaration(MemberDeclarationSyntax member)
    {
        return member is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax;
    }

    private static bool IsPartialType(MemberDeclarationSyntax member)
    {
        return member is TypeDeclarationSyntax typeDeclaration
            && typeDeclaration.Modifiers.Any(static modifier => modifier.IsKind(SyntaxKind.PartialKeyword));
    }

    private static string GetTypeName(MemberDeclarationSyntax member)
    {
        return member switch
        {
            BaseTypeDeclarationSyntax baseType => baseType.Identifier.ValueText,
            DelegateDeclarationSyntax @delegate => @delegate.Identifier.ValueText,
            _ => "type"
        };
    }

    private static string? GetInvocationName(InvocationExpressionSyntax invocation)
    {
        return invocation.Expression switch
        {
            MemberAccessExpressionSyntax memberAccess => memberAccess.Name.Identifier.ValueText,
            MemberBindingExpressionSyntax memberBinding => memberBinding.Name.Identifier.ValueText,
            IdentifierNameSyntax identifierName => identifierName.Identifier.ValueText,
            _ => null
        };
    }
}
