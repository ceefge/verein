using System.Net;
using System.Security.Authentication;

namespace Verein.Api.Tiden;

/// <summary>
/// Gemeinsame HTTP-Einstellungen für die Dienste des DWD (Geodienst der Warnungen, Open-Data-Server der MOSMIX-Vorhersage).
/// <para>
/// Im Linux-Container (OpenSSL 3) scheiterten Abrufe vereinzelt mit „SSL_ERROR_SSL … invalid session id“: .NET nimmt auf Linux
/// TLS-Sitzungen wieder auf (Session Resumption), und die Server des DWD bzw. ihr CDN lehnen eine zwischengespeicherte Sitzung
/// gelegentlich ab, statt einen vollständigen Handshake zu verlangen. Deshalb wird die Wiederaufnahme für diese Clients
/// abgeschaltet (<see cref="System.Net.Security.SslClientAuthenticationOptions.AllowTlsResume"/>), Verbindungen leben höchstens
/// zwei Minuten, und ein Abruf, dessen TLS-Aufbau dennoch scheitert, wird einmal wiederholt.
/// </para>
/// </summary>
public static class DwdHttp
{
    public static SocketsHttpHandler Handler() => new()
    {
        PooledConnectionLifetime = TimeSpan.FromMinutes(2),
        PooledConnectionIdleTimeout = TimeSpan.FromSeconds(30),
        AutomaticDecompression = DecompressionMethods.All,
        SslOptions = { AllowTlsResume = false },
    };

    /// <summary>Wiederholt eine Anfrage einmal, wenn der TLS-Aufbau scheitert (nur für GET ohne Inhalt).</summary>
    public sealed class TlsWiederholung : DelegatingHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            try
            {
                return await base.SendAsync(request, cancellationToken);
            }
            catch (HttpRequestException ex) when (IstTlsFehler(ex) && request.Method == HttpMethod.Get && request.Content is null
                                                  && !cancellationToken.IsCancellationRequested)
            {
                return await base.SendAsync(request, cancellationToken);
            }
        }
    }

    internal static bool IstTlsFehler(Exception ex)
    {
        for (var e = ex.InnerException; e is not null; e = e.InnerException)
        {
            if (e is AuthenticationException)
            {
                return true;
            }
        }

        return ex is HttpRequestException { HttpRequestError: HttpRequestError.SecureConnectionError };
    }
}
