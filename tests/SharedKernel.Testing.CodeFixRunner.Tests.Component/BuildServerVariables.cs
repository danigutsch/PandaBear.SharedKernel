using System.Diagnostics;
using SharedKernel.Processes;

namespace SharedKernel.Testing.CodeFixRunner.Tests.Component;

/// <summary>Reads the variables of <see cref="ProcessEnvironment.BuildServerOptOut"/> as sorted <c>name=value</c> pairs.</summary>
internal static class BuildServerVariables
{
    /// <summary>The pairs a child has when it starts no compiler server, reusable MSBuild node or MSBuild server.</summary>
    public static string[] OptOut =>
        [.. ProcessEnvironment.BuildServerOptOut.Select(static variable => variable.Key + "=" + variable.Value).Order(StringComparer.Ordinal)];

    /// <summary>The pairs the child of <paramref name="startInfo"/> receives, whatever the case of their names.</summary>
    public static string[] Of(ProcessStartInfo startInfo) =>
        [.. startInfo.Environment
            .Where(static variable => ProcessEnvironment.BuildServerOptOut.Keys.Contains(variable.Key, StringComparer.OrdinalIgnoreCase))
            .Select(static variable => variable.Key + "=" + variable.Value)
            .Order(StringComparer.Ordinal)];
}
