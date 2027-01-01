namespace SharedKernel.CI.Tool.Tests;

/// <summary>Checks the security rules that every reusable workflow follows.</summary>
internal static class ReusableWorkflowRules
{
    /// <summary>Returns the violations in a workflow file.</summary>
    /// <param name="file">The path of the workflow.</param>
    public static List<string> Check(string file)
    {
        List<string> violations = [];
        var name = Path.GetFileName(file);
        var lines = File.ReadAllText(file).Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var jobsStart = Array.IndexOf(lines, "jobs:");
        var jobKeys = lines.Skip(jobsStart + 1).TakeWhile(static line => line.Length == 0 || line.AsSpan().StartsWith(' ')).Where(static line => line.StartsWith("  ", StringComparison.Ordinal) && !line.StartsWith("   ", StringComparison.Ordinal) && line.AsSpan().EndsWith(':')).Select(static line => line.Trim().TrimEnd(':')).ToArray();
        var workflow = string.Join('\n', lines);
        if (workflow.Contains("secrets:", StringComparison.Ordinal))
        {
            violations.Add(name + ": declares or passes secrets");
        }

        foreach (var key in jobKeys)
        {
            if (!WorkflowJobs.Read(workflow, key).Contains("\n    permissions:\n", StringComparison.Ordinal))
            {
                violations.Add(name + ": job " + key + " has no explicit permissions");
            }
        }

        for (var index = 0; index < lines.Length; index++)
        {
            violations.AddRange(StepViolations(lines, index).Select(violation => name + ": " + violation));
        }

        return violations;
    }

    private static List<string> StepViolations(string[] lines, int index)
    {
        List<string> violations = [];
        var line = lines[index];
        if (line.Contains("uses: actions/checkout@", StringComparison.Ordinal)
            && !lines.Skip(index + 1).TakeWhile(static next => !next.TrimStart().StartsWith("- ", StringComparison.Ordinal) && !next.TrimStart().StartsWith("uses:", StringComparison.Ordinal) && !next.TrimStart().StartsWith("run:", StringComparison.Ordinal)).Any(static next => next.Trim() == "persist-credentials: false"))
        {
            violations.Add("checkout at line " + (index + 1) + " keeps credentials");
        }

        if (line.TrimStart().StartsWith("run:", StringComparison.Ordinal))
        {
            var indent = line.Length - line.TrimStart().Length;
            var block = line.TrimEnd().AsSpan().EndsWith('|') || line.TrimEnd().AsSpan().EndsWith('>')
                ? lines.Skip(index + 1).TakeWhile(next => next.Length == 0 || next.Length - next.TrimStart().Length > indent)
                : [line];
            if (block.Any(static text => text.Contains("${{ inputs.", StringComparison.Ordinal)))
            {
                violations.Add("run block at line " + (index + 1) + " interpolates an input");
            }
        }

        return violations;
    }
}
