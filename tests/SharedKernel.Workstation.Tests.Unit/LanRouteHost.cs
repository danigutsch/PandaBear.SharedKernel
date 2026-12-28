namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>
/// The programs of a host that is on the local network <see cref="Prefix"/> through <c>wlan0</c>, while the overlay network has a route for the same prefix.
/// </summary>
internal sealed class LanRouteHost
{
    /// <summary>The prefix of the local network.</summary>
    public const string Prefix = "10.20.30.0/24";

    /// <summary>The section that declares the overlay network, with the prefix in the file <c>lan/prefix</c>.</summary>
    public const string Section = """ "lanRoute": { "prefixFile": "lan/prefix", "overlayTable": 77, "overlayDevice": "overlay0", "priority": 5000 } """;

    /// <summary>The active connection of <c>wlan0</c>.</summary>
    public const string Profile = "11111111-2222-3333-4444-555555555555";

    /// <summary>A connection that stores the rule and is not active on <c>wlan0</c>.</summary>
    public const string OtherProfile = "99999999-2222-3333-4444-555555555555";

    /// <summary>The rule as the command gives it to NetworkManager.</summary>
    public const string Given = $"priority 5000 to {Prefix} table 254 suppress_prefixlength 0";

    /// <summary>The rule as NetworkManager prints it.</summary>
    public const string Saved = $"priority 5000 to {Prefix} suppress_prefixlength 0 table 254";

    /// <summary>The rule without its limit, as NetworkManager prints it.</summary>
    public const string SavedWithoutLimit = $"priority 5000 to {Prefix} table 254";

    /// <summary>The rule as the kernel has it.</summary>
    public const string Active = """{"priority":5000,"src":"all","dst":"10.20.30.0","dstlen":24,"table":"main","suppress_prefixlen":0}""";

    /// <summary>The rule without its limit, as the kernel has it.</summary>
    public const string ActiveWithoutLimit = """{"priority":5000,"src":"all","dst":"10.20.30.0","dstlen":24,"table":"main"}""";

    /// <summary>Gets or sets the rule of the kernel that selects the table of the overlay network.</summary>
    public string OverlayRule { get; set; } = """{"priority":5100,"src":"all","table":"77"}""";

    /// <summary>Gets or sets the rules of the kernel besides that one, as JSON.</summary>
    public string Rules { get; set; } = string.Empty;

    /// <summary>Gets or sets the routes of the overlay table for the prefix.</summary>
    public string OverlayRoutes { get; set; } = $$"""[{"dst":"{{Prefix}}","dev":"overlay0","flags":[]}]""";

    /// <summary>Gets or sets the routes of the main table for the prefix.</summary>
    public string LinkRoutes { get; set; } = Link("wlan0");

    /// <summary>Gets or sets the address of <c>wlan0</c>.</summary>
    public string Address { get; set; } = "10.20.30.7";

    /// <summary>Gets or sets the answer of NetworkManager to the question for its active connections.</summary>
    public ProcessOutput Connections { get; set; } = new(0, $"{OtherProfile}:eth0\n{Profile}:wlan0\n");

    /// <summary>Gets or sets the routing rules that the connection stores.</summary>
    public string SavedRules { get; set; } = string.Empty;

    /// <summary>Gets or sets what NetworkManager answers to a change that it refuses, or <see langword="null"/>.</summary>
    public ProcessOutput? Refusal { get; set; }

    /// <summary>Gets or sets what happens when the connection is applied again, which puts the stored rule into the kernel without a value.</summary>
    public Action? Reapplying { get; set; }

    /// <summary>Gets the changes in order.</summary>
    public List<string> Changes { get; } = [];

    /// <summary>Returns the routes of a network that is on the link of a device.</summary>
    public static string Link(string device) =>
        $$"""[{"dst":"{{Prefix}}","dev":"{{device}}","protocol":"kernel","scope":"link","prefsrc":"10.20.30.7","metric":600,"flags":[]}]""";

    /// <summary>Answers a program.</summary>
    /// <param name="command">The program and its arguments, without <c>sudo</c>.</param>
    /// <param name="isElevated">Whether it runs as root.</param>
    public ProcessOutput Answer(string command, bool isElevated) => (command, isElevated) switch
    {
        ("/usr/sbin/ip -j -4 rule show", false) => new ProcessOutput(0, $"[{string.Join(',', new[] { """{"priority":0,"src":"all","table":"local"}""", OverlayRule, Rules }.Where(static rule => rule.Length > 0))}]\n"),
        ($"/usr/sbin/ip -j -4 route show table 77 exact {Prefix}", false) => new ProcessOutput(0, OverlayRoutes),
        ($"/usr/sbin/ip -j -4 route show table main exact {Prefix}", false) => new ProcessOutput(0, LinkRoutes),
        ("/usr/sbin/ip -j -4 address show dev wlan0 scope global", false) =>
            new ProcessOutput(0, $$"""[{},{"ifname":"wlan0","addr_info":[{"family":"inet","local":"{{Address}}","prefixlen":24,"scope":"global"}]}]"""),
        ("/usr/bin/nmcli -t -f UUID,DEVICE connection show --active", false) => Connections,
        ($"/usr/bin/nmcli -g ipv4.routing-rules connection show uuid {Profile}", false) => new ProcessOutput(0, SavedRules + "\n"),
        ($"/usr/bin/nmcli -g ipv4.routing-rules connection show uuid {OtherProfile}", false) => new ProcessOutput(0, Saved + "\n"),
        ($"/usr/bin/nmcli connection modify uuid {Profile} +ipv4.routing-rules {Given}", true) => Change("modify", () => SavedRules += (SavedRules.Length > 0 ? ", " : string.Empty) + Saved),
        ("/usr/bin/nmcli device reapply wlan0", true) => Change("reapply", Reapplying ?? (() => Rules = Active)),
        _ => throw new InvalidOperationException($"The host got {command}{(isElevated ? " as root" : string.Empty)}."),
    };

    private ProcessOutput Change(string name, Action change)
    {
        if (Refusal is not null)
        {
            return Refusal;
        }

        Changes.Add(name);
        change();
        return new ProcessOutput(0, string.Empty);
    }
}
