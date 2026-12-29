namespace SharedKernel.Testing.Analyzers;

/// <summary>
/// Exposes the public diagnostic identifiers for repository testing analyzers.
/// </summary>
public static class TestingDiagnosticIds
{
    /// <summary>Diagnostic for name-based test activity subscriptions.</summary>
    public const string ActivityListenerSourceIdentity = "SKTEST010";

    /// <summary>Diagnostic for SUT construction in an explicit Act phase.</summary>
    public const string SutConstructionInAct = "SKTEST016";

    /// <summary>Diagnostic for a public assertion without a userMessage overload.</summary>
    public const string AssertionUserMessageOverload = "SKTEST017";

    /// <summary>Diagnostic for assertion-like LINQ Single calls in tests.</summary>
    public const string LinqSingleAssertion = "SKTEST012";

    /// <summary>Diagnostic for parenthesized assertion targets.</summary>
    public const string ParenthesizedAssertion = "SKTEST013";

    /// <summary>Diagnostic for conditional access that skips an assertion.</summary>
    public const string ConditionalAssertion = "SKTEST014";

    /// <summary>Diagnostic for direct Playwright assertions with a repository replacement.</summary>
    public const string PlaywrightAssertion = "SKTEST015";

    /// <summary>Diagnostic emitted for a safely inlineable one-use assertion delegate.</summary>
    public const string AssertionDelegateInlining = "SKTEST011";

    /// <summary>
    /// Diagnostic emitted when a test method uses local pragma warning suppression directives.
    /// </summary>
    public const string TestMethodWarningSuppression = "SKTEST001";

    /// <summary>
    /// Diagnostic emitted when an xUnit test method does not follow the repository underscore naming convention.
    /// </summary>
    public const string XunitTestMethodNaming = "SKTEST002";

    /// <summary>
    /// Diagnostic emitted when an xUnit test method is missing configured trait metadata.
    /// </summary>
    public const string XunitTestMethodRequiredTrait = "SKTEST003";

    /// <summary>
    /// Diagnostic emitted when an xUnit test class declares helper members directly.
    /// </summary>
    public const string XunitTestClassHelperMethod = "SKTEST004";

    /// <summary>
    /// Diagnostic emitted when a serial xUnit collection definition is missing a justification.
    /// </summary>
    public const string XunitSerialCollectionJustification = "SKTEST005";

    /// <summary>
    /// Diagnostic emitted when test code calls xUnit assertions directly.
    /// </summary>
    public const string XunitAssertionWrapper = "SKTEST006";

    /// <summary>
    /// Diagnostic emitted when a complete explicit Arrange/Act/Assert marker set in an xUnit test method is out of order.
    /// </summary>
    public const string XunitArrangeActAssertMarkers = "SKTEST007";

    /// <summary>
    /// Diagnostic emitted when an xUnit test method contains a try statement.
    /// </summary>
    public const string XunitTryFinallyCleanup = "SKTEST008";

    /// <summary>
    /// Diagnostic emitted when xUnit trait metadata uses a string literal where a canonical constant exists.
    /// </summary>
    public const string XunitTraitConstantUsage = "SKTEST009";

    /// <summary>
    /// Diagnostic emitted when an xUnit test method has no valid, unambiguous test scope.
    /// </summary>
    public const string XunitTestScope = "SKTEST018";

    /// <summary>
    /// Diagnostic emitted when code waits for a page or frame address with Playwright's <c>WaitForURLAsync</c>.
    /// </summary>
    public const string PlaywrightUrlWait = "SKTEST020";

    /// <summary>
    /// Diagnostic emitted when a <c>sharedkernel_testing_additional_allowed_segments</c> entry cannot name a test method name segment.
    /// </summary>
    public const string InvalidAdditionalAllowedSegment = "SKTEST021";

    /// <summary>
    /// Diagnostic emitted when a test creates a <c>StringWriter</c> whose captured text would end lines with the platform line ending.
    /// </summary>
    public const string StringWriterNewLine = "SKTEST022";

    /// <summary>Diagnostic for direct dependency injection operations inside an xUnit test body.</summary>
    public const string DirectDependencyInjection = "SKTEST023";

    /// <summary>Diagnostic for a fixed delay on a Playwright page or frame.</summary>
    public const string PlaywrightFixedDelay = "SKTEST024";

    /// <summary>Diagnostic for a test or data row that is skipped without a SkipUnless or SkipWhen condition.</summary>
    public const string UnconditionalSkip = "SKTEST025";

    /// <summary>Diagnostic for a finite Thread.Sleep or Task.Delay in test code.</summary>
    public const string FixedDurationDelay = "SKTEST026";

    /// <summary>Diagnostic emitted when an xUnit test method has no <c>// Act</c> marker.</summary>
    public const string XunitActMarker = "SKTEST027";

    /// <summary>Diagnostic for test code that sets an environment variable where nothing restores it.</summary>
    public const string UnrestoredEnvironmentVariable = "SKTEST028";

    /// <summary>Diagnostic for a static key or hash object that threads would share.</summary>
    public const string SharedCryptographyObject = "SKTEST029";
}
