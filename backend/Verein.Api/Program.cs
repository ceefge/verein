using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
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
// Geheimnisse aus der Verwaltung (SMTP-Kennwort, KI-Schlüssel) verschlüsselt speichern. Die Schlüssel müssen einen Neustart
// überleben: im Container DataProtection__KeysPath=/keys (Volume dp_keys), sonst der Standardort des Benutzers.
var dataProtection = builder.Services.AddDataProtection().SetApplicationName("Verein");
if (builder.Configuration["DataProtection:KeysPath"] is { Length: > 0 } keysPath)
{
    dataProtection.PersistKeysToFileSystem(new DirectoryInfo(keysPath));
}

builder.Services.AddSingleton<GeheimnisSchutz>();
builder.Services.AddSingleton<ISmtpPruefung, SmtpPruefung>();
// KI-Assistent: Anbieter nur nach Einrichtung unter Verwaltung → KI-Assistent; Hilfe aus dem Frontend-Build (wwwroot/hilfe.json).
builder.Services.AddHttpClient(Verein.Api.Ki.KiClientFabrik.HttpName, c => c.Timeout = TimeSpan.FromSeconds(120));
// Jeder Abruf bei externen Diensten (DWD, BSH, Open-Meteo, OpenStreetMap, OpenSeaMap …) kommt ins Protokoll.
builder.Services.AddSingleton<Microsoft.Extensions.Http.IHttpMessageHandlerBuilderFilter, Verein.Api.Protokollierung.DatenabrufProtokollFilter>();
builder.Services.AddSingleton<Verein.Api.Ki.IKiClientFabrik, Verein.Api.Ki.KiClientFabrik>();
builder.Services.AddSingleton<Verein.Api.Ki.HilfeInhalt>();
builder.Services.AddScoped<SicherheitsHinweis>();
builder.Services.AddScoped<Anmeldeschutz>();

builder.Services.AddScoped<AuthService>();
builder.Services.AddAuthentication(TokenAuthenticationHandler.SchemeName)
    .AddScheme<AuthenticationSchemeOptions, TokenAuthenticationHandler>(TokenAuthenticationHandler.SchemeName, null);
builder.Services.AddRechte();

// Module: Reihenfolge = Reihenfolge im Menü. „mitglieder“ ist immer aktiv.
builder.Services.AddVereinModule(new MitgliederModul(), new EventsModul(), new ChatModul(), new Verein.Api.Boote.BooteModul(), new Verein.Api.Schluessel.SchluesselModul(), new HafenModul(), new ArbeitsstundenModul(),
    new BeitraegeModul(), new Verein.Api.Kassenbuch.KassenbuchModul(), new Verein.Api.Tiden.TidenModul());
builder.Services.AddSignalR();
builder.Services.AddHostedService<Verein.Api.Plattform.MailVersandDienst>();
// Benachrichtigungen per Signal über signal-cli-rest-api (App:Signal); ohne Einrichtung bleibt Signal aus.
builder.Services.AddHttpClient<ISignalClient, SignalClient>(c => c.Timeout = TimeSpan.FromSeconds(30));
builder.Services.AddHostedService<SignalVersandDienst>();
builder.Services.AddHostedService<ChatMailDienst>();
builder.Services.AddHostedService<AufbewahrungsDienst>();
builder.Services.AddHostedService<KanalInaktivDienst>();

var authLimit = builder.Configuration.GetValue("App:AuthRequestsPerMinute", 20);
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy(AuthEndpoints.RateLimitPolicy, http => RateLimitPartition.GetFixedWindowLimiter(
        http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = authLimit, Window = TimeSpan.FromMinutes(1) }));
    // Mitglieder ändern ihre Bankverbindung selbst: wenige Versuche je Konto (zusätzlich höchstens 3 Online-Mandate je Tag).
    options.AddPolicy(Verein.Api.Beitraege.MandatOnline.RateLimitPolicy, http => RateLimitPartition.GetFixedWindowLimiter(
        http.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(10) }));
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
        await Verein.Api.Plattform.Berechtigungsgruppen.AdminAbgleichenAsync(db, CancellationToken.None);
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
        await DemoDaten.SeedLastschriftAsync(app.Services, options.Zone, app.Logger, CancellationToken.None);
        await DemoDaten.SeedLastschriftlaufAsync(app.Services, options.Zone, app.Logger, CancellationToken.None);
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

// Sicherheits-Kopfzeilen: Seiten der App nur mit eigenen Skripten (CSP); Dateien und Daten der API zusätzlich in einer Sandbox,
// damit ein geöffnetes Dokument nie als Teil der App läuft. nosniff überall: der Browser deutet kein Format um.
app.Use((ctx, next) =>
{
    // Beim Eintritt bestimmen: bei Antworten ohne Inhalt (z. B. 401) ist der Pfad beim Senden schon wieder samt Basis gesetzt.
    var api = ctx.Request.Path.StartsWithSegments("/api");
    ctx.Response.OnStarting(() =>
    {
        var h = ctx.Response.Headers;
        h.XContentTypeOptions = "nosniff";
        h["Referrer-Policy"] = "strict-origin-when-cross-origin";
        h["Permissions-Policy"] = "geolocation=(self), camera=(), microphone=(), payment=(), usb=()";
        h["Cross-Origin-Resource-Policy"] = "same-origin";
        if (api)
        {
            h.ContentSecurityPolicy = "default-src 'none'; sandbox; frame-ancestors 'none'";
        }
        else
        {
            h.XFrameOptions = "DENY";
            h.ContentSecurityPolicy = "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; "
                + "font-src 'self' data:; connect-src 'self'; media-src 'self' blob:; worker-src 'self' blob:; frame-src 'self' blob:; "
                + "object-src 'self' blob:; base-uri 'self'; form-action 'self'; frame-ancestors 'none'";
        }

        return Task.CompletedTask;
    });
    return next(ctx);
});

app.UseRouting();
app.UseDefaultFiles();
// index.html nie aus dem Cache (verweist auf die gehashten Bundles des aktuellen Builds), /assets dagegen lange.
var dateiTypen = new Microsoft.AspNetCore.StaticFiles.FileExtensionContentTypeProvider();
dateiTypen.Mappings[".webmanifest"] = "application/manifest+json"; // Web-App-Manifest (Startbildschirm)
app.UseStaticFiles(new StaticFileOptions
{
    ContentTypeProvider = dateiTypen,
    OnPrepareResponse = ctx => ctx.Context.Response.Headers.CacheControl =
        ctx.Context.Request.Path.StartsWithSegments("/assets") ? "public, max-age=31536000, immutable" : "no-cache",
});
app.UseAuthentication();
app.UseKennwortPflicht();
app.UseRateLimiter();
app.UseAuthorization();

app.MapGet("/api/health", () => Results.Ok(new { status = "ok", version = typeof(Program).Assembly.GetName().Version?.ToString(3) }));
// Android-App zum Herunterladen: {DatenVerzeichnis}/app/verein.apk, beim Deployment abgelegt (README „Android-App“).
// Ohne Anmeldung, damit sie sich direkt im Browser des Handys laden lässt; die APK enthält nur die Hülle, keine Daten.
app.MapGet("/api/app/verein.apk", (IOptions<AppOptions> options) =>
{
    var datei = Path.Combine(options.Value.DatenPfad("app"), "verein.apk");
    return File.Exists(datei)
        ? Results.File(datei, "application/vnd.android.package-archive", "verein.apk", enableRangeProcessing: true)
        : Results.NotFound();
}).AllowAnonymous();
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
