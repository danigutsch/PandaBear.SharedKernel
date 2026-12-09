using System.Globalization;

namespace SharedKernel.Inventory.Tool;

/// <summary>Renders a drill plan as the lines an operator reads before a stop.</summary>
internal static class DrillPlanText
{
    /// <summary>Renders the plan.</summary>
    /// <param name="plan">The plan.</param>
    /// <param name="drill">The declaration it came from.</param>
    internal static IReadOnlyList<string> Render(DrillPlan plan, DrillDeclaration drill)
    {
        var restart = $"restart at    {DrillPlan.Clock(plan.RestartAt)}" + (drill.RestartUnit is null ? string.Empty : $"  (arm the restart before the stop, unit {drill.RestartUnit})");
        return
        [
            $"window        {Time(drill.WindowStart)}-{Time(drill.WindowEnd)} local ({DrillPlan.Duration(plan.WindowEnd - plan.WindowStart)}), from the drill declaration",
            $"required down {(int)drill.RequiredDown.TotalSeconds}s, from the alert's own staleness and its for: clause",
            $"margin        {(int)drill.RestartMargin.TotalSeconds}s past that, so the restart is unambiguously after the for: elapsed",
            $"down for      {DrillPlan.Duration(plan.Down)}",
            $"latest start  {DrillPlan.Clock(plan.LatestStart)}",
            $"stop at       {DrillPlan.Clock(plan.StopAt)}",
            restart,
            $"verdict       {(plan.Allowed ? "PROCEED" : "REFUSE")} - {plan.Reason}"
        ];
    }

    private static string Time(TimeSpan time) => time.ToString("hh\\:mm", CultureInfo.InvariantCulture);
}
