### New Rules

Rule ID | Category | Severity | Notes
--------|----------|----------|--------------------
SKDOM001 | Design | Warning | Domain-model properties should not expose non-private setters
SKDOM002 | Design | Warning | Domain-model properties should not expose mutable collections outside their assembly
SKDOM003 | Design | Warning | Domain code should not read the ambient clock (DateTime.Now, UtcNow, Today, DateTimeOffset.Now, UtcNow, Guid.CreateVersion7())
SKDOM004 | Naming | Warning | Top-level static classes whose public methods all return Result or Result<T> should end with Errors
