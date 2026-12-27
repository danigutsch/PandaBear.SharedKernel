### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|--------------------
SKSTYLE001 | Style | Warning | Method name should not end with Async unless an inherited contract requires it
SKSTYLE002 | Style | Warning | CancellationToken parameters should be named ct
SKSTYLE003 | Style | Warning | CancellationToken parameters should not declare default values
SKSTYLE004 | Style | Warning | Source files should not declare more than one top-level type
SKSTYLE005 | Style | Warning | Generic type names should not include suffixes that repeat generic arity
SKSTYLE006 | Style | Warning | Catch filters should not suppress every OperationCanceledException without checking the operation token
SKSTYLE007 | Style | Warning | Production logging should use source-generated LoggerMessage methods
SKSTYLE008 | Style | Warning | Domain event types implementing IDomainEvent should end with DomainEvent
SKSTYLE009 | Style | Warning | Result-returning methods should be able to return a failure Result
SKSTYLE010 | Style | Warning | Result-returning methods should use Option for not-found outcomes
SKSTYLE011 | IO | Disabled | Review whole-input reads in size-sensitive code; enable warning severity for selected production scopes
SKSTYLE012 | Style | Warning | Replace registered direct C# string literals with their canonical constant
SKSTYLE013 | Style | Warning | Governed literal catalog must be valid and unambiguous
SKSTYLE014 | Style | Warning | Use TimeProvider for current time
SKSTYLE015 | Style | Disabled | Require case-insensitive property names on API JSON contexts; enable for API payload scopes
SKSTYLE016 | Style | Warning | File name should match its single top-level type
SKSTYLE017 | Style | Warning | Internal types and members, which CS1591 does not cover, should have XML documentation
SKSTYLE018 | Style | Warning | Documented members should list each exception they throw in an exception tag
SKSTYLE019 | Style | Disabled | An initialized Result can use Map for a guarded success projection
SKSTYLE020 | Maintainability | Disabled | Review routines exceeding a configurable nesting-weighted complexity threshold
SKSTYLE021 | Style | Warning | Functions returning a task from another call should be async and await it
SKSTYLE022 | Style | Disabled | Integration event types implementing IIntegrationEvent should end with IntegrationEvent; enable warning severity where event names are repository-owned
SKSTYLE023 | Style | Warning | Empty catch blocks should contain a comment that explains why the exception is ignored
SKSTYLE024 | Style | Warning | SuppressMessage attributes should state a real justification
SKSTYLE025 | Style | Warning | pragma warning disable directives should carry a trailing justification comment
SKSTYLE026 | Style | Warning | pragma warning disable directives inside code should be restored in the same file
SKSTYLE027 | Style | Warning | Avoid the dynamic type
SKSTYLE028 | Style | Warning | Production code should drive Task.Delay and Thread.Sleep waits through TimeProvider
SKSTYLE029 | Style | Warning | RuleExemption attributes should name the rule and state a real reason
SKSTYLE030 | Design | Warning | InternalsVisibleTo should name only test assemblies
SKSTYLE031 | Style | Disabled | Comments inside bodies restate code; name the code, or start the comment with WHY: or WORKAROUND: and the reason
SKSTYLE032 | Style | Disabled | Members of types hidden from other assemblies should be public rather than internal
SKSTYLE033 | Style | Warning | Suppressions and exemptions should name rules and categories through constants
SKSTYLE034 | Style | Warning | A justification that several suppressions repeat should be one constant
SKSTYLE035 | Style | Disabled | Member access on a parenthesized await should use a named variable
SKSTYLE036 | Style | Warning | Production code should await a task instead of blocking on Wait, Result or GetAwaiter().GetResult()
SKSTYLE037 | Style | Warning | Production code should not decide on the text of an exception message
