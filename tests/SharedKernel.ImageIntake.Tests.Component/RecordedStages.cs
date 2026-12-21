namespace SharedKernel.ImageIntake.Tests.Component;

/// <summary>Records the stages the intake completes, through its hooks.</summary>
internal sealed class RecordedStages
{
    private readonly List<ImageIntakeStage> stages = [];

    /// <summary>Gets hooks that record every completed stage.</summary>
    public ImageIntakeHooks Hooks => new() { StageCompleted = (stage, _) => stages.Add(stage) };

    /// <summary>Asserts that exactly <paramref name="expected"/> completed, in this order.</summary>
    /// <param name="expected">The completed stages in order.</param>
    public void ShouldHaveCompleted(params ImageIntakeStage[] expected) => stages.ShouldBe([.. expected]);
}
