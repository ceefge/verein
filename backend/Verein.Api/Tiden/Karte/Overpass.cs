using System.Net;

namespace Verein.Api.Tiden.Karte;

/// <summary>Abfragen an die Overpass-API von OpenStreetMap: Hauptserver und öffentliche Ausweichserver der Reihe nach.</summary>
internal static class Overpass
{
    /// <summary>Overpass-Server: der Hauptserver und öffentliche Ausweichserver.</summary>
    public static readonly string[] Urls =
    [
        "https://overpass-api.de/api/interpreter",
        "https://maps.mail.ru/osm/tools/overpass/api/interpreter",
        "https://overpass.private.coffee/api/interpreter",
    ];

    /// <summary>Abfrage senden; überlastete oder fehlerhafte Server (auch HTML-Fehlerseiten mit Status 200) werden übersprungen.</summary>
    public static async Task<string> AbfragenAsync(HttpClient client, string abfrage, CancellationToken ct)
    {
        HttpRequestException? letzter = null;
        foreach (var url in Urls)
        {
            using var inhalt = new FormUrlEncodedContent([new KeyValuePair<string, string>("data", abfrage)]);
            try
            {
                using var res = await client.PostAsync(new Uri(url), inhalt, ct);
                if (res.StatusCode is HttpStatusCode.TooManyRequests or HttpStatusCode.GatewayTimeout or HttpStatusCode.ServiceUnavailable or HttpStatusCode.BadGateway)
                {
                    letzter = new HttpRequestException($"Overpass ausgelastet ({(int)res.StatusCode}).");
                    continue;
                }

                res.EnsureSuccessStatusCode();
                var body = await res.Content.ReadAsStringAsync(ct);
                if (!body.AsSpan().TrimStart().StartsWith("{"))
                {
                    letzter = new HttpRequestException("Overpass ausgelastet.");
                    continue;
                }

                return body;
            }
            catch (HttpRequestException ex)
            {
                letzter = ex;
            }
        }

        throw letzter ?? new HttpRequestException("Overpass nicht erreichbar.");
    }
}
