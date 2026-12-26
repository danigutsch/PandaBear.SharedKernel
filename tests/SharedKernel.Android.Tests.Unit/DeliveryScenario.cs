using System.Text;

namespace SharedKernel.Android.Tests.Unit;

/// <summary>A phone, and rendered files for it.</summary>
internal sealed class DeliveryScenario : IDisposable
{
    private const string Source = "https://github.com/example/new";
    private const string App = """{"id":"org.example.first","name":"First","additionalSettings":"{\"trackOnly\":false}"}""";

    /// <summary>The record of the known app on a phone, with more members.</summary>
    public const string OnPhone = """{"id":"org.example.first","name":"First","additionalSettings":"{\"trackOnly\":false,\"custom\":7}","latestVersion":"9"}""";

    /// <summary>A rendered import file.</summary>
    public static readonly byte[] Import = Encoding.UTF8.GetBytes("{\"apps\":[]}\n");

    /// <summary>The link that adds an unknown app.</summary>
    public static readonly string Discovery = "obtainium://add/" + Uri.EscapeDataString(Source);

    /// <summary>The link that imports a known app.</summary>
    public static readonly string Batch = "obtainium://apps/" + Uri.EscapeDataString($"[{App}]");

    /// <summary>A rendered link file with both links.</summary>
    public static readonly byte[] Links = Encoding.UTF8.GetBytes($$"""{"version":1,"links":["{{Discovery}}","{{Batch}}"]}""");

    /// <summary>Gets the phone.</summary>
    public FakePhone Phone { get; } = new();

    /// <summary>Gets what the delivery reported.</summary>
    public InvariantStringWriter Output { get; } = new();

    /// <summary>Opens the phone for a delivery.</summary>
    public async Task<ObtainiumDelivery> Delivery() => new(await Phone.Open(), Phone.Settings, new QuickPollTimeProvider());

    /// <summary>Opens the links, and confirms each one on the phone.</summary>
    public async Task Open(ObtainiumDelivery delivery, TimeSpan timeout)
    {
        Phone.OnLink = link => Phone.Track(link == Discovery ? "org.example.new" : "org.example.first", link == Discovery ? $$"""{"id":"org.example.new","url":"{{Source}}/"}""" : OnPhone);
        await delivery.OpenLinks(Links, timeout, Output, TestContext.Current.CancellationToken);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        Output.Dispose();
        Phone.Dispose();
    }
}
