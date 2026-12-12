using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace Verein.Api.Plattform;

/// <summary>
/// Ver- und entschlüsselt Geheimnisse aus der Verwaltung (SMTP-Kennwort, KI-Schlüssel) vor der Ablage in der Datenbank –
/// mit ASP.NET Core Data Protection. Die Schlüssel liegen unter <c>DataProtection:KeysPath</c> (im Container <c>/keys</c>,
/// eigenes Volume); gehen sie verloren, lassen sich gespeicherte Geheimnisse nicht mehr lesen und müssen neu eingegeben werden.
/// Geheimnisse verlassen den Server nie: die Oberfläche erfährt nur, ob eines gesetzt ist.
/// </summary>
public sealed class GeheimnisSchutz(IDataProtectionProvider provider)
{
    public const string MailKennwort = "Verein.Mail.Kennwort.v1";
    public const string KiSchluessel = "Verein.Ki.Schluessel.v1";

    public string Schuetzen(string zweck, string klartext) => provider.CreateProtector(zweck).Protect(klartext);

    /// <summary>Klartext; <c>null</c>, wenn leer oder nicht mehr entschlüsselbar (Schlüssel verloren).</summary>
    public string? Lesen(string zweck, string? geschuetzt)
    {
        if (string.IsNullOrEmpty(geschuetzt))
        {
            return null;
        }

        try
        {
            return provider.CreateProtector(zweck).Unprotect(geschuetzt);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }
}
