using System.Globalization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using StockFlow.ServiceDefaults;
using StockFlow.Web.Api;
using StockFlow.Web.Components;

var culture = CultureInfo.GetCultureInfo("fr-FR");
CultureInfo.DefaultThreadCurrentCulture = culture;
CultureInfo.DefaultThreadCurrentUICulture = culture;

var builder = WebApplication.CreateBuilder(args);

// Les appels HTTP vers l'API propagent l'en-tête W3C « traceparent » :
// dans Jaeger, une action du back-office se suit jusqu'à PostgreSQL, RabbitMQ et NotifyHub.
builder.AddObservability("stockflow-web");

builder.Services.AddRazorComponents().AddInteractiveServerComponents();

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/account/login";
        options.Cookie.Name = "stockflow.backoffice";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Strict;
        // Le cookie expire en même temps que le jeton JWT qu'il contient.
        options.SlidingExpiration = false;
    });
builder.Services.AddAuthorization();
builder.Services.AddCascadingAuthenticationState();
builder.Services.AddHealthChecks();

builder.Services.AddHttpClient<StockFlowApiClient>(client =>
    client.BaseAddress = new Uri(builder.Configuration["Services:StockFlowApi"] ?? "http://localhost:5000/"));
builder.Services.AddHttpClient<NotifyHubClient>(client =>
    client.BaseAddress = new Uri(builder.Configuration["Services:NotifyHub"] ?? "http://localhost:5001/"));

var app = builder.Build();

if (!app.Environment.IsDevelopment()) app.UseExceptionHandler("/error", createScopeForErrors: true);

app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

app.MapRazorComponents<App>().AddInteractiveServerRenderMode();

app.MapPost("/account/logout", async (HttpContext http) =>
{
    await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return Results.LocalRedirect("/account/login");
});

// Jeton expiré pendant la navigation : déconnexion puis retour à la page de connexion avec un message.
app.MapGet("/account/expired", async (HttpContext http) =>
{
    await http.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return Results.LocalRedirect("/account/login?expired=true");
});

app.MapHealthChecks("/health");
app.MapObservabilityEndpoints();

app.Run();
