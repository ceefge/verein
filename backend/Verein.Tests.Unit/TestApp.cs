using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Verein.Api.Auth;
using Verein.Core.Plattform;
using Verein.Data;
using Verein.Data.Protokollierung;

namespace Verein.Tests.Unit;

/// <summary>
/// Die echte API im Testserver: EF Core InMemory statt PostgreSQL, keine Hintergrunddienste (kein Mailversand), flüchtige
/// Data-Protection-Schlüssel und eine Test-Anmeldung über Kopfzeilen (<c>X-Test-Konto</c>, <c>X-Test-Rechte</c>).
/// Externe Dienste (SMTP, KI-Anbieter) ersetzen die Tests über <see cref="Ersetzen"/> durch Fakes.
/// </summary>
public sealed class TestApp : WebApplicationFactory<Program>
{
    private readonly string datenbank = "verein-test-" + Guid.NewGuid();

    public Action<IServiceCollection>? Ersetzen { get; init; }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("Database:SkipMigrate", "true");
        builder.UseSetting("App:DemoDaten", "false");
        builder.UseSetting("App:Mail:Host", "");
        builder.UseSetting("App:Karte:Vorladen", "false");
        builder.UseSetting("DataProtection:KeysPath", "");
        builder.ConfigureLogging(l => l.SetMinimumLevel(LogLevel.Warning));
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<DbContextOptions<VereinDbContext>>();
            services.RemoveAll<IDbContextOptionsConfiguration<VereinDbContext>>();
            services.RemoveAll<IHostedService>();
            services.AddDbContext<VereinDbContext>((sp, o) => o.UseInMemoryDatabase(datenbank)
                .AddInterceptors(sp.GetRequiredService<ProtokollInterceptor>()));
            services.RemoveAll<IDataProtectionProvider>();
            services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
            services.AddAuthentication(o =>
                {
                    o.DefaultScheme = TestAnmeldung.Schema;
                    o.DefaultAuthenticateScheme = TestAnmeldung.Schema;
                    o.DefaultChallengeScheme = TestAnmeldung.Schema;
                })
                .AddScheme<AuthenticationSchemeOptions, TestAnmeldung>(TestAnmeldung.Schema, null);
            Ersetzen?.Invoke(services);
        });
    }

    /// <summary>Client als angemeldetes Konto mit genau diesen Rechten.</summary>
    public HttpClient Als(Guid kontoId, params string[] rechte)
    {
        var c = CreateClient();
        c.DefaultRequestHeaders.Add(TestAnmeldung.KontoKopf, kontoId.ToString());
        c.DefaultRequestHeaders.Add(TestAnmeldung.RechteKopf, string.Join(',', rechte));
        c.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        return c;
    }

    public async Task MitDbAsync(Func<VereinDbContext, Task> aktion)
    {
        using var scope = Services.CreateScope();
        await aktion(scope.ServiceProvider.GetRequiredService<VereinDbContext>());
    }

    public async Task<T> MitDbAsync<T>(Func<VereinDbContext, Task<T>> aktion)
    {
        using var scope = Services.CreateScope();
        return await aktion(scope.ServiceProvider.GetRequiredService<VereinDbContext>());
    }

    /// <summary>Konto anlegen (für Tests, die eine E-Mail-Adresse oder ein Mitglied brauchen).</summary>
    public async Task<Guid> KontoAsync(string email = "admin@verein.test", string name = "Ada Admin")
    {
        var konto = new Konto { Email = email, Name = name, PasswordHash = "-" };
        await MitDbAsync(async db =>
        {
            db.Konten.Add(konto);
            await db.SaveChangesAsync();
        });
        return konto.Id;
    }
}

/// <summary>Anmeldung aus Kopfzeilen; ohne Kopfzeile keine Anmeldung (→ 401).</summary>
public sealed class TestAnmeldung(IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string Schema = "Test";
    public const string KontoKopf = "X-Test-Konto";
    public const string RechteKopf = "X-Test-Rechte";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(KontoKopf, out var konto))
        {
            return AuthenticateResult.NoResult();
        }

        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, konto.ToString()), new(ClaimTypes.Name, "Test") };
        claims.AddRange(Request.Headers[RechteKopf].ToString().Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(r => new Claim(Berechtigung.RechtClaim, r.Trim())));

        // Wie TokenAuthenticationHandler: Pflicht zum Kennwortwechsel aus dem Konto.
        if (Guid.TryParse(konto.ToString(), out var id))
        {
            var db = Context.RequestServices.GetRequiredService<VereinDbContext>();
            if (await db.Konten.AsNoTracking().AnyAsync(k => k.Id == id && k.MussKennwortAendern))
            {
                claims.Add(new Claim(KennwortPflicht.Claim, "1"));
            }
        }

        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, Schema));
        return AuthenticateResult.Success(new AuthenticationTicket(principal, Schema));
    }
}
