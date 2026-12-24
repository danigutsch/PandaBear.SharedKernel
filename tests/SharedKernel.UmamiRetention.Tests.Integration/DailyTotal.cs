namespace SharedKernel.UmamiRetention.Tests.Integration;

/// <summary>One row of the daily totals.</summary>
/// <param name="Day">The day in UTC.</param>
/// <param name="WebsiteId">The id of the website, link or pixel.</param>
/// <param name="Page">The page, or <see langword="null"/> for the remainder of a day's small groups.</param>
/// <param name="Referrer">The referring site.</param>
/// <param name="Country">The country.</param>
/// <param name="Device">The device type.</param>
/// <param name="Views">The number of views.</param>
internal sealed record DailyTotal(DateOnly Day, Guid WebsiteId, string? Page, string? Referrer, string? Country, string? Device, long Views);
