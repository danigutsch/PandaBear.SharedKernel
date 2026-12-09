using SharedKernel.ConfigurationFiles.Yaml;
using static SharedKernel.Inventory.Tool.OpenCloudSiteFile;
using static SharedKernel.Inventory.Tool.SiteDeclarationFields;

namespace SharedKernel.Inventory.Tool;

/// <summary>The declared commands that move the app-token service's impersonation switch on and back off.</summary>
/// <param name="Enable">Steps that turn impersonation on, in order. Each step is a command followed by its arguments.</param>
/// <param name="Disable">Steps that turn impersonation off again, in order.</param>
internal sealed record OpenCloudSwitch(IReadOnlyList<IReadOnlyList<string>> Enable, IReadOnlyList<IReadOnlyList<string>> Disable)
{
    /// <summary>Reads both step lists.</summary>
    /// <exception cref="FormatException">A list is missing, empty, too long or holds a step that is not a command with arguments.</exception>
    internal static OpenCloudSwitch Read(YamlValue node)
    {
        var fields = Fields(node, "enable", "disable");
        return new(Steps(fields["enable"]), Steps(fields["disable"]));
    }

    private static IReadOnlyList<string>[] Steps(YamlValue node)
    {
        var steps = Items(node).Select(static step => (IReadOnlyList<string>)[.. Items(step).Select(static argument => Scalar(argument, static text => text.Length <= 1024))]).ToArray();
        return steps.Length is >= 1 and <= 4 && steps.All(static step => step.Count is >= 1 and <= 32) ? steps : throw Invalid();
    }
}
