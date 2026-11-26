using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using StockFlow.Api;
using StockFlow.Api.Auth;
using StockFlow.Api.Endpoints;
using StockFlow.Application;
using StockFlow.Application.Abstractions;
using StockFlow.Infrastructure;
using StockFlow.Infrastructure.Persistence;
using StockFlow.ServiceDefaults;

var builder = WebApplication.CreateBuilder(args);

// ---------- Supervision : traces OpenTelemetry (Jaeger), métriques Prometheus ----------
builder.AddObservability("stockflow-api", StockFlowTelemetry.Name);

// ---------- Couches Application + Infrastructure (EF Core, RabbitMQ) ----------
builder.Services.AddStockFlow(builder.Configuration);
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, HttpContextCurrentUser>();

// ---------- Authentification JWT ----------
var jwt = builder.Configuration.GetSection("Jwt").Get<JwtOptions>() ?? new JwtOptions();
if (jwt.SigningKey.Length < 32)
    throw new InvalidOperationException("Jwt:SigningKey doit contenir au moins 32 caractères.");
builder.Services.Configure<JwtOptions>(builder.Configuration.GetSection("Jwt"));
builder.Services.Configure<List<DemoUser>>(builder.Configuration.GetSection("DemoUsers"));
builder.Services.AddSingleton<TokenService>();
builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o => o.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidIssuer = jwt.Issuer,
        ValidateAudience = true,
        ValidAudience = jwt.Audience,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey)),
        ClockSkew = TimeSpan.FromSeconds(30),
    });
builder.Services.AddAuthorization();

// ---------- Erreurs, Swagger, santé ----------
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
builder.Services.AddHealthChecks();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "StockFlow API",
        Version = "v1",
        Description = "Gestion des produits, des stocks et des commandes, avec journal des mouvements et commandes idempotentes. "
            + "Obtenez un jeton via /api/auth/token puis cliquez sur « Authorize ».",
    });
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Jeton JWT obtenu via POST /api/auth/token",
    });
    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme { Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" } },
            Array.Empty<string>()
        },
    });
});

var app = builder.Build();

app.UseExceptionHandler();
app.UseSwagger();
app.UseSwaggerUI(c => c.DocumentTitle = "StockFlow API");
app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/health");
app.MapObservabilityEndpoints();
app.MapGet("/", () => Results.Redirect("/swagger")).ExcludeFromDescription();
app.MapStockFlowEndpoints();

await InitializeDatabaseAsync(app);
app.Run();

// Application des migrations EF Core versionnées, puis données de démonstration.
// PostgreSQL peut démarrer après l'API (Docker) : on réessaie.
static async Task InitializeDatabaseAsync(WebApplication app)
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<StockFlowDbContext>();
    var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
    for (var attempt = 1; ; attempt++)
    {
        try
        {
            await db.Database.MigrateAsync();
            await SeedData.SeedAsync(db);
            return;
        }
        catch (Exception ex) when (attempt < 10)
        {
            logger.LogWarning("Base indisponible (tentative {Attempt}/10) : {Message}", attempt, ex.Message);
            await Task.Delay(TimeSpan.FromSeconds(3));
        }
    }
}

public partial class Program { }
