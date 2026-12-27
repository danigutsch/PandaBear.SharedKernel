# SharedKernel.CodeAnalysis

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Constants that name analyzer rules and their categories in suppressions, and attributes that SharedKernel analyzers and
generators read from the code they check.

## Rule and category constants

`RuleIds` names the rules of the .NET SDK (`CA`), the trimmer and Native AOT (`IL`), the public API analyzers (`RS`) and
SharedKernel (`SK`). `RuleCategories` names their categories. Use them in suppressions and exemptions instead of string
literals:

```csharp
using System.Diagnostics.CodeAnalysis;
using SharedKernel.CodeAnalysis;

[SuppressMessage(RuleCategories.Design, RuleIds.CA1031, Justification = "The host logs every exception it receives here.")]
```

Each rule constant is named after its value, so a search for `CA1031` still finds it, and its documentation is the title of the
rule. The compiler checks the spelling; it ignores a misspelled category and silently suppresses nothing for a misspelled rule.
`SKSTYLE033` in `PandaBear.SharedKernel.Style.Analyzers` reports the literals, and its code fix replaces them.

The compiler copies constants into the code that uses them and leaves `SuppressMessage` out of the assembly, so a library that
uses only the constants can reference this package with `PrivateAssets="all"` and adds no dependency for its consumers.

## Rule exemptions

`RuleExemptionAttribute` exempts one type or member, and the code declared inside it, from one SharedKernel rule. It names
the rule and requires a reason, so the exception and its justification sit on the declaration a reviewer reads, and the
rule itself decides not to report it, instead of a suppression hiding a reported diagnostic.

```csharp
using SharedKernel.CodeAnalysis;

[RuleExemption(RuleIds.SKSTYLE021, "Callers rely on the synchronous ArgumentNullException before the upload starts.")]
public Task Upload(Stream content, CancellationToken ct)
{
    ArgumentNullException.ThrowIfNull(content);
    return _store.Upload(content, ct);
}
```

Prefer changing a rule so it recognizes a legitimate shape. Use the attribute only for a declaration that the rule cannot
tell apart from a mistake by its shape, and put it on the narrowest declaration: the method rather than its type. It
cannot be applied to an assembly or a module.

## Rules that read it

| Rule | Package | Exempted declaration |
| --- | --- | --- |
| `SKSTYLE021` | `PandaBear.SharedKernel.Style.Analyzers` | A method, or a type, whose functions return another call's task on purpose, for example to throw synchronously. |
| `SKSTYLE036` | `PandaBear.SharedKernel.Style.Analyzers` | A synchronous member that has to block on a task and has no shape the rule recognizes, for example a callback that a terminal toolkit raises on its own loop. |
| `SKMED001` | `PandaBear.SharedKernel.Mediator.SourceGenerator` | A request or stream request type that no handler serves, for example a fixture that a test passes to a behavior directly. |
| `SKMED020` | `PandaBear.SharedKernel.Mediator.SourceGenerator`, `PandaBear.SharedKernel.Mediator.Analyzers` | A pipeline behavior type whose generic arity the generated mediator cannot use. |

Any other rule ignores the attribute and still reports the declaration. A rule identifier is compared without regard to
case and surrounding white space. An exemption whose reason is empty or white space exempts nothing.

`SKSTYLE029` in `PandaBear.SharedKernel.Style.Analyzers` reports an exemption with an empty rule identifier, one that
names a rule which does not read exemptions, or one with a reason that is missing, empty, white space, or a placeholder
from the shared justification list, such as `TODO`.

## Dependencies

None.

## See Also

- [SharedKernel.Style.Analyzers](https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Style.Analyzers/README.md#skstyle029)
- [SharedKernel.Mediator.SourceGenerator](https://github.com/danigutsch/PandaBear.SharedKernel/blob/main/src/SharedKernel/SharedKernel.Mediator.SourceGenerator/README.md)

## Package identity and availability

Package ID: `PandaBear.SharedKernel.CodeAnalysis`. C# namespace: `SharedKernel.CodeAnalysis`. Assembly/project identity:
`SharedKernel.CodeAnalysis`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.
