namespace SharedKernel.CodeMetrics;

/// <summary>A project to measure and the place of its report.</summary>
/// <param name="Project">The path of the project.</param>
/// <param name="Framework">The target framework.</param>
/// <param name="Report">The file that receives the report.</param>
public sealed record MeasuredProject(string Project, string Framework, string Report);
