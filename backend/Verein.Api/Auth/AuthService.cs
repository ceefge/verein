using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Verein.Core.Plattform;
using Verein.Data;

namespace Verein.Api.Auth;

public sealed record TokenPaar(string AccessToken, string RefreshToken, DateTimeOffset AccessExpiresAt, Konto Konto);

/// <summary>
/// Anmeldung und Token-Verwaltung – verkürzte Kopie aus OnlineTraining (<c>Auth/AuthService.cs</c>), bis der
/// gemeinsame Kern als Paket vorliegt (Architektur, Phase 0). Kennwörter mit BCrypt; Token sind Zufallswerte, von
/// denen nur der SHA-256-Hash in der DB liegt. Erneuern rotiert das Paar; Wiederverwendung widerruft die Sitzung.
/// </summary>
public sealed class AuthService(VereinDbContext db, TimeProvider clock)
{
    public static readonly TimeSpan AccessLifetime = TimeSpan.FromHours(1);
    public static readonly TimeSpan RefreshLifetime = TimeSpan.FromDays(30);

    private const string AccessPrefix = "vv_at_";
    private const string RefreshPrefix = "vv_rt_";

    public static string NormalizeEmail(string? email) => (email ?? string.Empty).Trim().ToLowerInvariant();

    public static string HashPassword(string password) => BCrypt.Net.BCrypt.HashPassword(password);

    public async Task<TokenPaar?> LoginAsync(string? email, string? password, CancellationToken ct)
    {
        var normalized = NormalizeEmail(email);
        var konto = await db.Konten.FirstOrDefaultAsync(k => k.Email == normalized, ct);
        if (konto is null || konto.Gesperrt || !VerifyPassword(password ?? string.Empty, konto.PasswordHash))
        {
            return null;
        }

        return await IssueAsync(konto, Guid.CreateVersion7(), ct);
    }

    public async Task<TokenPaar?> RefreshAsync(string? refreshToken, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(refreshToken) || !refreshToken.StartsWith(RefreshPrefix, StringComparison.Ordinal))
        {
            return null;
        }

        var hash = Hash(refreshToken);
        var token = await db.AuthTokens.FirstOrDefaultAsync(t => t.TokenHash == hash && t.Art == AuthTokenArt.Refresh, ct);
        if (token is null)
        {
            return null;
        }

        var now = clock.GetUtcNow();
        if (token.RevokedAt is not null)
        {
            // Wiederverwendung eines bereits rotierten Tokens: mögliches Abgreifen -> ganze Sitzung widerrufen.
            await RevokeFamilyAsync(token.FamilyId, ct);
            return null;
        }

        if (token.ExpiresAt <= now)
        {
            return null;
        }

        var konto = await db.Konten.FirstOrDefaultAsync(k => k.Id == token.KontoId, ct);
        if (konto is null || konto.Gesperrt)
        {
            return null;
        }

        token.RevokedAt = now;
        return await IssueAsync(konto, token.FamilyId, ct);
    }

    public async Task LogoutAsync(string? refreshToken, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return;
        }

        var hash = Hash(refreshToken);
        var token = await db.AuthTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (token is not null)
        {
            await RevokeFamilyAsync(token.FamilyId, ct);
        }
    }

    /// <summary>Zugriffs-Token auflösen: Konto und gültige Rechte, <c>null</c> wenn ungültig.</summary>
    public async Task<(Konto Konto, IReadOnlySet<string> Rechte)?> ResolveAccessAsync(string? accessToken, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(accessToken) || !accessToken.StartsWith(AccessPrefix, StringComparison.Ordinal))
        {
            return null;
        }

        var hash = Hash(accessToken);
        var now = clock.GetUtcNow();
        var kontoId = await db.AuthTokens
            .Where(t => t.TokenHash == hash && t.Art == AuthTokenArt.Access && t.RevokedAt == null && t.ExpiresAt > now)
            .Select(t => (Guid?)t.KontoId)
            .FirstOrDefaultAsync(ct);
        if (kontoId is null)
        {
            return null;
        }

        var konto = await db.Konten.AsNoTracking().FirstOrDefaultAsync(k => k.Id == kontoId, ct);
        if (konto is null || konto.Gesperrt)
        {
            return null;
        }

        return (konto, await RechteAsync(konto.Id, ct));
    }

    /// <summary>Rechte aus allen Rollen, deren Gültigkeit (Amtszeit) nicht abgelaufen ist.</summary>
    public async Task<IReadOnlySet<string>> RechteAsync(Guid kontoId, CancellationToken ct)
    {
        var heute = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var listen = await db.KontoRollen.AsNoTracking()
            .Where(r => r.KontoId == kontoId && (r.GueltigBis == null || r.GueltigBis >= heute))
            .Select(r => r.Rolle!.Rechte)
            .ToListAsync(ct);
        return listen.SelectMany(r => r).ToHashSet(StringComparer.Ordinal);
    }

    private async Task<TokenPaar> IssueAsync(Konto konto, Guid familyId, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var access = AccessPrefix + RandomToken();
        var refresh = RefreshPrefix + RandomToken();
        var accessExpires = now + AccessLifetime;
        konto.ZuletztAktiv = now;

        db.AuthTokens.Add(new AuthToken
        {
            KontoId = konto.Id, Art = AuthTokenArt.Access, TokenHash = Hash(access), FamilyId = familyId,
            ExpiresAt = accessExpires, CreatedAt = now,
        });
        db.AuthTokens.Add(new AuthToken
        {
            KontoId = konto.Id, Art = AuthTokenArt.Refresh, TokenHash = Hash(refresh), FamilyId = familyId,
            ExpiresAt = now + RefreshLifetime, CreatedAt = now,
        });

        await db.AuthTokens.Where(t => t.KontoId == konto.Id && t.ExpiresAt < now).ExecuteDeleteAsync(ct);
        await db.SaveChangesAsync(ct);
        return new TokenPaar(access, refresh, accessExpires, konto);
    }

    private async Task RevokeFamilyAsync(Guid familyId, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        await db.AuthTokens.Where(t => t.FamilyId == familyId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now), ct);
    }

    private static bool VerifyPassword(string password, string hash)
    {
        try
        {
            return BCrypt.Net.BCrypt.Verify(password, hash);
        }
        catch (BCrypt.Net.SaltParseException)
        {
            return false;
        }
    }

    private static string RandomToken() => Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(32));

    private static string Hash(string token) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
