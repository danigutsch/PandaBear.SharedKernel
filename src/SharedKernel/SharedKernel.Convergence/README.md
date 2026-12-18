# PandaBear.SharedKernel.Convergence

[![Repository-wide build status](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/danigutsch/PandaBear.SharedKernel/actions/workflows/ci.yml)

Packages remain preview (prerelease); stable packages, tags, and releases require separate authorization.

Preview and apply ordered changes. A step observes current state and plans changes; a run applies them in order with a
privilege decision for each change, observes again, and reports what is left. Targets the repository's .NET version,
references only `PandaBear.SharedKernel.Results`, and is trimming- and NativeAOT-compatible.

```csharp
using SharedKernel.Convergence;
using SharedKernel.Results;

var installed = false;
var packages = ConvergenceStep.From("packages", _ => Task.FromResult(installed
    ? StepObservation.Satisfied()
    : StepObservation.Changes(
    [
        new PlannedChange("Install the tool", ChangePrivilege.Elevated, _ =>
        {
            installed = true;
            return Task.FromResult(Result.Ok());
        }),
    ])));

var run = new ConvergenceRun([packages]);

var preview = await run.Run();                      // never changes anything
var applied = await run.Run(
    apply: true,
    authorizeElevation: (step, change) => step == "packages",
    cancellationToken: ct);

return applied.IsComplete ? 0 : 2;
```

- `IConvergenceStep` only observes. `StepObservation` is `Satisfied`, `Changes` (a non-empty list of `PlannedChange`) or
  `Blocked` (the step cannot be observed until an earlier step has been applied, such as a tool that is not installed yet).
- Each `PlannedChange` carries its own apply action. The action rechecks current state and treats an already satisfied
  change as success, so a repeated run is safe.
- A preview observes steps in order and stops at the first blocked step. It never calls an apply action.
- An apply observes a step, applies its changes in order, observes it again, and moves on only when the step is
  satisfied. A failed change (a failed `Result` or a thrown exception), an `Unsupported` change, an `Elevated` change the
  caller did not authorize, a blocked step, or a step still unsatisfied after its changes stops the run. Nothing is retried.
  Cancelling the token propagates before the next change.
- `ConvergenceReport` lists each observed step with its first observation, the changes attempted and the observation
  afterwards. `PlannedCount` is the number of changes the first observations planned and stays above zero after a
  successful apply, so it does not say whether anything is left. `IsBlocked` says a step could not be observed, and
  `IsComplete` says every observed step ended in the desired state; that is the value to test.

Map the report to an exit code in the host. The repository's command-line tools use 0 for clean, 1 for changes pending and 2 for
an error:

```csharp
if (report.IsComplete) return 0;
return report.ApplyRequested ? 2 : 1;   // a preview with changes or a block is "pending"; an apply that stopped is an error
```

## What it does not provide

The package starts no process, touches no file and escalates no privilege. The host supplies those through the apply
actions and the elevation callback, and maps the report to an exit code. A change description appears in reports and logs,
so it must not contain a secret; pass secrets to child processes on standard input or in their environment, never in the
description or the arguments. A failure's detail repeats the error text or the exception message verbatim, so keep secrets out of
those messages too. Exceptions thrown by a step's `Observe` or by the elevation callback are not recorded as failed changes; they
propagate from `Run`.

## Package identity and availability

Package ID: `PandaBear.SharedKernel.Convergence`. C# namespace: `SharedKernel.Convergence`. Assembly/project identity: `SharedKernel.Convergence`.

Source is public; registry publication remains deferred. Consume a validated candidate from an explicitly configured local/private feed. This README does not imply availability on nuget.org.
