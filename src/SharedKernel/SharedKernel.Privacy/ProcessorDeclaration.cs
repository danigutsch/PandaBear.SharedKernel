namespace SharedKernel.Privacy;

/// <summary>The party that receives visitor data from a feature, such as a self-hosted analytics server or a payment provider.</summary>
public sealed class ProcessorDeclaration
{
    /// <summary>Initializes the declaration.</summary>
    /// <param name="name">The name of the processor.</param>
    /// <param name="region">The country or region where the processor handles the data.</param>
    /// <param name="selfHosted">Whether the operator of the site runs the processor, so no third party receives the data.</param>
    /// <param name="noticeLink">The processor's privacy notice, an absolute <c>http</c> or <c>https</c> address, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentException"><paramref name="name"/> or <paramref name="region"/> is blank, or <paramref name="noticeLink"/> is not an absolute <c>http</c> or <c>https</c> address.</exception>
    public ProcessorDeclaration(string name, string region, bool selfHosted, Uri? noticeLink = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(region);
        if (noticeLink is not null && (!noticeLink.IsAbsoluteUri || noticeLink.Scheme is not ("http" or "https")))
        {
            throw new ArgumentException("The notice link must be an absolute http or https address.", nameof(noticeLink));
        }

        Name = name;
        Region = region;
        SelfHosted = selfHosted;
        NoticeLink = noticeLink;
    }

    /// <summary>Gets the name of the processor.</summary>
    public string Name { get; }

    /// <summary>
    /// Gets the name of the party that a visitor reads and that <see cref="DataTransfer.Processor"/> matches, by default
    /// <see cref="Name"/>. Set it where features declare one party under different names, so a page names the party one way.
    /// </summary>
    /// <remarks>
    /// <see cref="PrivacyCatalog.Version"/> covers <see cref="Name"/> and not this, so setting it does not ask visitors again. When the
    /// data goes to another party, change <see cref="Name"/>.
    /// </remarks>
    /// <exception cref="ArgumentException">The value is blank.</exception>
    public string Recipient
    {
        get => field ?? Name;
        init
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(value);
            field = value;
        }
    }

    /// <summary>Gets the country or region where the processor handles the data.</summary>
    public string Region { get; }

    /// <summary>Gets a value indicating whether the operator of the site runs the processor.</summary>
    public bool SelfHosted { get; }

    /// <summary>Gets the processor's privacy notice, or <see langword="null"/>.</summary>
    public Uri? NoticeLink { get; }
}
