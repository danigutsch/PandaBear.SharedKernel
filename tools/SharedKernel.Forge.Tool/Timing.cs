using System.CommandLine;

namespace SharedKernel.Forge.Tool;

/// <summary>The options that say how long a command waits for checks and how often it asks.</summary>
internal sealed class Timing
{
    private const double MaxHours = 168;
    private const int MinIntervalSeconds = 5;
    private const int MaxIntervalSeconds = 3600;

    /// <summary>Creates the options.</summary>
    public Timing()
    {
        Hours = new Option<double>("--hours") { Description = "Hours after which the command gives up, more than 0 and at most 168.", HelpName = "hours", DefaultValueFactory = static _ => 3 };
        Hours.Validators.Add(static result =>
        {
            if (result.GetValueOrDefault<double>() is not (> 0 and <= MaxHours))
            {
                result.AddError("--hours requires a number above 0 and at most 168.");
            }
        });
        Interval = new Option<int>("--interval") { Description = "Seconds between two rounds that have nothing to do, from 5 to 3600.", HelpName = "seconds", DefaultValueFactory = static _ => 60 };
        Interval.Validators.Add(static result =>
        {
            if (result.GetValueOrDefault<int>() is not (>= MinIntervalSeconds and <= MaxIntervalSeconds))
            {
                result.AddError("--interval requires a whole number from 5 to 3600.");
            }
        });
    }

    /// <summary>Gets <c>--hours</c>.</summary>
    public Option<double> Hours { get; }

    /// <summary>Gets <c>--interval</c>.</summary>
    public Option<int> Interval { get; }

    /// <summary>Reads the parsed values.</summary>
    public TrainOptions Read(ParseResult parseResult, bool watch) =>
        new(TimeSpan.FromHours(parseResult.GetValue(Hours)), TimeSpan.FromSeconds(parseResult.GetValue(Interval)), watch);
}
