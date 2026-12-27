namespace SharedKernel.Style.Analyzers;

/// <summary>
/// Exposes the public diagnostic identifiers for repository style analyzers.
/// </summary>
public static class StyleDiagnosticIds
{
    /// <summary>Diagnostic for direct wall-clock reads.</summary>
    public const string DirectCurrentTime = "SKSTYLE014";

    /// <summary>
    /// Diagnostic emitted when a method name ends with <c>Async</c> without requiring that suffix.
    /// </summary>
    public const string AsyncSuffix = "SKSTYLE001";

    /// <summary>
    /// Diagnostic emitted when a <see cref="CancellationToken"/> parameter is not named <c>ct</c>.
    /// </summary>
    public const string CancellationTokenParameterName = "SKSTYLE002";

    /// <summary>
    /// Diagnostic emitted when a <see cref="CancellationToken"/> parameter declares a default value.
    /// </summary>
    public const string CancellationTokenDefaultValue = "SKSTYLE003";

    /// <summary>
    /// Diagnostic emitted when a source file declares more than one top-level type.
    /// </summary>
    public const string MultipleTopLevelTypesPerFile = "SKSTYLE004";

    /// <summary>
    /// Diagnostic emitted when a generic type name includes a suffix that repeats its generic arity.
    /// </summary>
    public const string GenericTypeNameSuffix = "SKSTYLE005";

    /// <summary>
    /// Diagnostic emitted when a catch filter suppresses all <see cref="OperationCanceledException" /> values.
    /// </summary>
    public const string BroadOperationCanceledExceptionFilter = "SKSTYLE006";

    /// <summary>
    /// Diagnostic emitted when production code uses direct logger calls instead of source-generated logging methods.
    /// </summary>
    public const string NonSourceGeneratedLogging = "SKSTYLE007";

    /// <summary>
    /// Diagnostic emitted when a domain event type does not end with <c>DomainEvent</c>.
    /// </summary>
    public const string DomainEventSuffix = "SKSTYLE008";

    /// <summary>
    /// Diagnostic emitted when a method returns only successful <c>SharedKernel.Results.Result</c> values.
    /// </summary>
    public const string SuccessOnlyResultMethod = "SKSTYLE009";

    /// <summary>
    /// Diagnostic emitted when a method uses <c>Result&lt;T&gt;</c> only to distinguish a value from not found.
    /// </summary>
    public const string OptionalResultMethod = "SKSTYLE010";

    /// <summary>
    /// Diagnostic emitted for whole-input reads in explicitly enabled size-sensitive scopes.
    /// </summary>
    public const string UnboundedWholeRead = "SKSTYLE011";

    /// <summary>Diagnostic emitted for a registered direct string literal.</summary>
    public const string GovernedLiteral = "SKSTYLE012";

    /// <summary>Diagnostic emitted for invalid governed-literal metadata.</summary>
    public const string InvalidGovernedLiteralCatalog = "SKSTYLE013";

    /// <summary>Diagnostic emitted for an API JSON serializer context without case-insensitive property names.</summary>
    public const string CaseInsensitiveJsonContext = "SKSTYLE015";

    /// <summary>Diagnostic emitted when a file's single top-level type does not match the file name.</summary>
    public const string FileNameMismatch = "SKSTYLE016";

    /// <summary>Diagnostic emitted for an internal type or member that lacks XML documentation.</summary>
    public const string UndocumentedMember = "SKSTYLE017";

    /// <summary>Diagnostic emitted when a documented member throws an exception that its XML documentation does not list.</summary>
    public const string UndocumentedThrownException = "SKSTYLE018";

    /// <summary>Diagnostic emitted for a result guard that can use a safe success projection.</summary>
    public const string GuardedResultProjection = "SKSTYLE019";

    /// <summary>Diagnostic emitted when a function returns another call's task without awaiting it in an async function.</summary>
    public const string ElidedAwait = "SKSTYLE021";

    /// <summary>
    /// Diagnostic emitted when an integration event type does not end with <c>IntegrationEvent</c>.
    /// </summary>
    public const string IntegrationEventSuffix = "SKSTYLE022";

    /// <summary>Diagnostic emitted for an empty catch block without a comment that explains it.</summary>
    public const string EmptyCatchJustification = "SKSTYLE023";

    /// <summary>Diagnostic emitted for a SuppressMessage or UnconditionalSuppressMessage attribute without a real justification.</summary>
    public const string SuppressionJustification = "SKSTYLE024";

    /// <summary>Diagnostic emitted for a <c>#pragma warning disable</c> directive without a trailing comment that justifies it.</summary>
    public const string PragmaJustification = "SKSTYLE025";

    /// <summary>Diagnostic emitted for a <c>#pragma warning disable</c> directive inside a file's code that no later directive restores.</summary>
    public const string UnrestoredPragma = "SKSTYLE026";

    /// <summary>Diagnostic emitted for a use of the <c>dynamic</c> type.</summary>
    public const string DynamicType = "SKSTYLE027";

    /// <summary>Diagnostic emitted for a <c>Task.Delay</c> or <c>Thread.Sleep</c> in production code that takes no <c>TimeProvider</c>.</summary>
    public const string DelayWithoutTimeProvider = "SKSTYLE028";

    /// <summary>Diagnostic emitted for a <c>RuleExemption</c> attribute without a rule identifier or a real reason.</summary>
    public const string RuleExemptionReason = "SKSTYLE029";

    /// <summary>Diagnostic emitted for an <c>InternalsVisibleTo</c> grant to an assembly that is not a test assembly.</summary>
    public const string InternalsVisibleToNonTestAssembly = "SKSTYLE030";

    /// <summary>Diagnostic emitted for a <c>//</c> or <c>/* */</c> comment inside a member body, accessor, initializer or top-level statement.</summary>
    public const string InlineComment = "SKSTYLE031";

    /// <summary>Diagnostic emitted for an <c>internal</c> member of a type that other assemblies cannot see.</summary>
    public const string InternalMemberOfInternalType = "SKSTYLE032";
    /// <summary>Diagnostic emitted for a suppression or exemption that names its rule or category with a string literal.</summary>
    public const string SuppressionLiteral = "SKSTYLE033";

    /// <summary>Diagnostic emitted for a justification that several suppressions of a project repeat as a string literal.</summary>
    public const string RepeatedJustification = "SKSTYLE034";

    /// <summary>Diagnostic emitted for a member or element read directly from a parenthesized <c>await</c>.</summary>
    public const string AwaitMemberAccess = "SKSTYLE035";

    /// <summary>Diagnostic emitted for production code that blocks a thread on a task.</summary>
    public const string BlockingWait = "SKSTYLE036";

    /// <summary>Diagnostic emitted for production code that decides on the text of an exception message.</summary>
    public const string ExceptionMessageMatch = "SKSTYLE037";
}
