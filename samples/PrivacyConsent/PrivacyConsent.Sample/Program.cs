using Microsoft.AspNetCore.Antiforgery;
using PrivacyConsent.Sample;
using SharedKernel.AspNetCore.Consent;
using SharedKernel.AspNetCore.Localization;
using SharedKernel.AspNetCore.WebAnalytics;
using SharedKernel.Privacy;

var builder = WebApplication.CreateBuilder(args);

builder.AddConsent();

// WHY: The facts about the operator come from the OperatorProfile section of appsettings.json, so no page holds them.
builder.AddOperatorProfile();
builder.Services.AddRazorComponents();

// WHY: Umami is on only when ConnectionStrings:umami is set, as "Endpoint=<base address>;WebsiteId=<id>".
// Without it nothing is registered, so the catalog does not list web analytics.
builder.AddPageViews(options => options.Hostname = "localhost").AddUmami();

// WHY: The site has a language switch that remembers the visitor's explicit choice in a session cookie, so it declares the cookie.
// It is strictly necessary and needs no consent.
builder.Services.AddCultureChoiceCookie();

// WHY: A stub third-party processor the sample never calls. It needs consent, so the banner shows.
builder.Services.AddProcessingDeclaration(new ProcessingDeclaration(
    "Sample analytics",
    "Counts page views with a third-party analytics service (a stub: the sample sends nothing).",
    ConsentCategory.Analytics,
    dataFlow: new DataFlowDeclaration(["page path"], new ProcessorDeclaration("Example Analytics", "United States", selfHosted: false))));

var app = builder.Build();

app.UseForwardedHeaders();
app.UseConsent();
app.UseRequestLocalization("en", "pt-BR");
app.UsePageViews();
app.UseAntiforgery();
app.MapConsent();
app.MapStaticAssets();

app.MapGet("/", (HttpContext context, IConsentAccessor consent, IAntiforgery antiforgery) =>
{
    var body = "<h1>Privacy and consent sample</h1><p><a href=\"/cookie-policy\">Cookie policy</a></p><p><a href=\"/privacy\">Privacy notice</a></p>";
    if (consent.GetState(context).IsDecisionNeeded)
    {
        var token = antiforgery.GetAndStoreTokens(context);
        body += $"""
            <form method="post" action="/consent/accept">
              <input type="hidden" name="{token.FormFieldName}" value="{token.RequestToken}">
              <input type="hidden" name="returnUrl" value="/">
              <button>Accept all</button>
            </form>
            <form method="post" action="/consent/reject">
              <input type="hidden" name="{token.FormFieldName}" value="{token.RequestToken}">
              <input type="hidden" name="returnUrl" value="/">
              <button>Reject all</button>
            </form>
            """;
    }

    return Results.Content($"<!doctype html><html lang=\"en\"><title>Sample</title><body>{body}</body></html>", "text/html");
});

app.MapGet("/cookie-policy", (PrivacyCatalog catalog) =>
    Results.Content($"<!doctype html><html lang=\"en\"><title>Cookie policy</title><body>{CookiePolicyPage.Render(catalog)}</body></html>", "text/html"));

app.MapRazorComponents<PrivacyNoticePage>();

app.Run();
