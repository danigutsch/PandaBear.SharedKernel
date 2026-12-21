using SharedKernel.Results;

namespace SharedKernel.Convergence.Tests.Unit;

/// <summary>An apply action that succeeds and counts how often a run applied it, to show that a run did or did not reach it.</summary>
internal sealed class ChangeProbe
{
    /// <summary>Gets how many times the change was applied.</summary>
    public int Applications { get; private set; }

    /// <summary>Gets the apply action: it counts one application and succeeds.</summary>
    public Func<Result> Apply => () =>
    {
        Applications++;
        return Result.Ok();
    };
}
