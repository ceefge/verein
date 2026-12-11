using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Verein.Api;
using Verein.Api.Arbeitsstunden;
using Verein.Api.Auth;
using Verein.Api.Beitraege;
using Verein.Api.Chat;
using Verein.Api.Events;
using Verein.Api.Hafen;
using Verein.Api.Mitglieder;
using Verein.Api.Modulsystem;
using Verein.Api.Plattform;
using Verein.Api.Protokollierung;
using Verein.Api.Seed;
using Verein.Data;
using Verein.Data.Protokollierung;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<AppOptions>(builder.Configuration.GetSection(AppOptions.Section));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<Vereinszeit>();

var connection = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("ConnectionStrings:DefaultConnection fehlt.");
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<HttpProtokollKontext>();
builder.Services.AddScoped<IProtokollKontext>(sp => sp.GetRequiredService<HttpProtokollKontext>());
builder.Services.AddScoped<ProtokollInterceptor>();
builder.Services.AddDbContext<VereinDbContext>((sp, o) => o.UseNpgsql(connection).UseSnakeCaseNamingConvention()
    .AddInterceptors(sp.GetRequiredService<ProtokollInterceptor>()));
builder.Services.AddScoped<SicherheitsHinweis>();
builder.Services.AddScoped<Anmeldeschutz>();

builder.Services.AddScoped<AuthService>();
builder.Services.AddAuthentication(TokenAuthenticationHandler.SchemeName)
    .AddScheme<AuthenticationSchemeOptions, TokenAuthenticationHandler>(TokenAuthenticationHandler.SchemeName, null);
builder.Services.AddRechte();

// Module: Reihenfolge = Reihenfolge im Menü. „mitglieder“ ist immer aktiv.
builder.Services.AddVereinModule(new MitgliederModul(), new EventsModul(), new ChatModul(), new Verein.Api.Boote.BooteModul(), new Verein.Api.Schluessel.SchluesselModul(), new HafenModul(), new ArbeitsstundenModul(),
    new BeitraegeModul(), new Verein.Api.Tiden.TidenModul());
builder.Services.AddSignalR();
builder.Services.AddHostedService<Verein.Api.Plattform.MailVersandDienst>();
builder.Services.AddHostedService<ChatMailDienst>();
builder.Services.AddHostedService<AufbewahrungsDienst>();
QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;

var authLimit = builder.Configuration.GetValue("App:AuthRequestsPerMinute", 20);
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(AuthEndpoints.RateLimitPolicy, http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = authLimit, Window = TimeSpan.FromMinutes(1) }));
});

var trustProxy = builder.Configuration.GetValue("App:TrustForwardedHeaders", false);
if (trustProxy)
{
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
    });
}

builder.Services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.PropertyNameCaseInsensitive = true;
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});
builder.Services.AddProblemDetails();

var app = builder.Build();

if (!app.Configuration.GetValue("Database:SkipMigrate", false))
{
    using (var scope = app.Services.CreateScope())
    {
        var db = scope.ServiceProvider.GetRequiredService<VereinDbContext>();
        await db.Database.MigrateAsync();
        await app.Services.GetRequiredService<ModulStatus>().LadenAsync(db, CancellationToken.None);
    }

    var options = app.Services.GetRequiredService<IOptions<AppOptions>>().Value;
    if (options.DemoDaten)
    {
        await DemoDaten.SeedAsync(app.Services, options.Zone, app.Logger, CancellationToken.None);
        await DemoDaten.SeedErweiterungAsync(app.Services, options.Zone, app.Logger, CancellationToken.None);
        await DemoDaten.SeedArbeitsdienstAsync(app.Services, options.Zone, app.Logger, CancellationToken.None);
        await DemoDaten.SeedVereinsbooteAsync(app.Services, options.Zone, app.Logger, CancellationToken.None);
        await DemoDaten.SeedStundenzettelAsync(app.Services, options.Zone, app.Logger, CancellationToken.None);
        await DemoDaten.SeedSchluesselAsync(app.Services, options.Zone, app.Logger, CancellationToken.None);
        await DemoDaten.SeedHaftpflichtAsync(app.Services, options.Zone, app.Logger, CancellationToken.None);
    }
}

if (trustProxy)
{
    app.UseForwardedHeaders();
}

app.UseExceptionHandler();

// Betrieb unter einem Unterpfad, z. B. https://quescall.csbg.de/verein (App:BasisPfad = /verein). Das Frontend muss mit
// demselben Pfad gebaut sein (VEREIN_BASIS). Danach explizit UseRouting, damit nach dem Abtrennen geroutet wird.
var basisPfad = app.Configuration["App:BasisPfad"]?.TrimEnd('/');
if (!string.IsNullOrEmpty(basisPfad))
{
    app.UsePathBase(basisPfad);
    app.Use((ctx, next) =>
    {
        // „/verein“ ohne Schrägstrich → „/verein/“, sonst stimmen relative Bezüge im Browser nicht.
        if (ctx.Request.PathBase.HasValue && !ctx.Request.Path.HasValue)
        {
            ctx.Response.Redirect(ctx.Request.PathBase + "/" + ctx.Request.QueryString);
            return Task.CompletedTask;
        }

        return next(ctx);
    });
}

app.UseRouting();
app.UseDefaultFiles();
// index.html nie aus dem Cache (verweist auf die gehashten Bundles des aktuellen Builds), /assets dagegen lange.
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx => ctx.Context.Response.Headers.CacheControl =
        ctx.Context.Request.Path.StartsWithSegments("/assets") ? "public, max-age=31536000, immutable" : "no-cache",
});
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

app.MapGet("/api/health", () => Results.Ok(new { status = "ok", version = typeof(Program).Assembly.GetName().Version?.ToString(3) }));
app.MapAuthEndpoints();
app.MapProtokoll();
app.MapRechtstexte();
app.MapVereinModule();
app.MapHub<ChatHub>(ChatHub.Pfad);

app.MapFallback("/api/{**rest}", () => Results.NotFound());
app.MapPlattform();
app.MapFallbackToFile("index.html", new StaticFileOptions
{
    OnPrepareResponse = ctx => ctx.Context.Response.Headers.CacheControl = "no-cache",
});

await app.RunAsync();

/// <summary>Für WebApplicationFactory in künftigen Integrationstests.</summary>
public partial class Program;
