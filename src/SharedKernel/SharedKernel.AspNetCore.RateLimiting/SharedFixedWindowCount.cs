namespace SharedKernel.AspNetCore.RateLimiting;

/// <summary>The count of a shared fixed window after an increment.</summary>
/// <param name="Count">The permits counted in the window, including the increment.</param>
/// <param name="ResetsIn">The time until the window resets.</param>
public readonly record struct SharedFixedWindowCount(long Count, TimeSpan ResetsIn);
