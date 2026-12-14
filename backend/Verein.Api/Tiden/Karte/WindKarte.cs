using Microsoft.Extensions.Options;

namespace Verein.Api.Tiden.Karte;

/// <summary>Zeitschritte der Wind- und Strömungspfeile: jetzt, +1 h, +2 h … +48 h ab der laufenden vollen Stunde (UTC).</summary>
public static class Zeitschritte
{
    public static readonly IReadOnlyList<int> Stunden = [.. Enumerable.Range(0, 49)];

    /// <summary>Beginn der laufenden Stunde.</summary>
    public static DateTimeOffset Start(DateTimeOffset jetzt)
    {
        var utc = jetzt.ToUniversalTime();
        return new DateTimeOffset(utc.Year, utc.Month, utc.Day, utc.Hour, 0, 0, TimeSpan.Zero);
    }

    /// <summary>
    /// MOSMIX-Stundenwert für die Stunde ab <paramref name="ziel"/>: Werte stehen am Ende ihrer Stunde, also der erste Zeitschritt
    /// nach dem Ziel, höchstens 90 Minuten danach; sonst −1.
    /// </summary>
    public static int MosmixIndex(IReadOnlyList<DateTimeOffset> zeiten, DateTimeOffset ziel)
    {
        ArgumentNullException.ThrowIfNull(zeiten);
        for (var i = 0; i < zeiten.Count; i++)
        {
            if (zeiten[i] > ziel)
            {
                return zeiten[i] - ziel <= TimeSpan.FromMinutes(90) ? i : -1;
            }
        }

        return -1;
    }

    /// <summary>Augenblickswert nächst <paramref name="ziel"/> (höchstens 90 Minuten entfernt); sonst −1.</summary>
    public static int NaechsterIndex(IReadOnlyList<DateTimeOffset> zeiten, DateTimeOffset ziel)
    {
        ArgumentNullException.ThrowIfNull(zeiten);
        var best = -1;
        var abstand = TimeSpan.FromMinutes(90);
        for (var i = 0; i < zeiten.Count; i++)
        {
            var d = (zeiten[i] - ziel).Duration();
            if (d <= abstand)
            {
                best = i;
                abstand = d;
            }
        }

        return best;
    }
}

/// <summary>
/// Windpfeile der Karte (<c>GET /api/tiden/karte/wind</c>): an den MOSMIX-Stationen von Nord- und Ostsee (<see cref="Wetterstationen.Karte"/>)
/// Mittelwind (FF), Richtung (DD, woher) und Böen (FX1) für jetzt und alle drei Stunden bis +48 h. Quelle: Deutscher Wetterdienst.
/// </summary>
public static class WindKarte
{
    /// <summary>
    /// Wind einer Stunde: Knoten, Beaufort, Richtung woher in Grad, Böen in Knoten; bei der eigenen Mischung der Windmodelle dazu
    /// die Streuung zwischen den Modellen (Knoten, Grad) und wie viele Modelle eingingen.
    /// </summary>
    public sealed record WindWertDto(int Kn, int Bft, int Grad, int? BoeKn, double? StreuungKn = null, int? StreuungGrad = null, int? Modelle = null);

    /// <summary>Eine Station; <c>Werte</c> je Zeitschritt (<c>null</c> = kein Wert), leer, wenn die Station nicht abrufbar ist.</summary>
    public sealed record WindStationDto(string Id, string Name, double Breite, double Laenge, bool Verfuegbar, IReadOnlyList<WindWertDto?> Werte);

    /// <summary>Mit <c>Laedt</c> läuft gerade ein Abruf (<c>Fortschritt</c> in Prozent); die Karte fragt dann nach kurzer Zeit erneut.</summary>
    public sealed record WindDto(DateTimeOffset Start, IReadOnlyList<int> Stunden, DateTimeOffset? Ausgabe, IReadOnlyList<WindStationDto> Stationen,
        bool Laedt = false, int? Fortschritt = null);

    /// <summary>Werte einer Vorhersage zu den Zeitschritten ab <paramref name="start"/>.</summary>
    public static List<WindWertDto?> Werte(MosmixVorhersage v, DateTimeOffset start, IReadOnlyList<int> stunden)
    {
        ArgumentNullException.ThrowIfNull(v);
        ArgumentNullException.ThrowIfNull(stunden);
        var erg = new List<WindWertDto?>();
        foreach (var h in stunden)
        {
            var i = Zeitschritte.MosmixIndex(v.Zeiten, start.AddHours(h));
            if (i < 0 || v.Wert("FF", i) is not { } ff || v.Wert("DD", i) is not { } dd)
            {
                erg.Add(null);
                continue;
            }

            erg.Add(new WindWertDto(DwdWetter.Knoten(ff), DwdWetter.Beaufort(ff), (int)Math.Round(((dd % 360) + 360) % 360) % 360,
                v.Wert("FX1", i) is { } fx ? DwdWetter.Knoten(fx) : null));
        }

        return erg;
    }

    internal static async Task<IResult> WindAsync(DwdWetter dwd, IOptions<WetterOptionen> o, Vereinszeit zeit, TidenKarte.Speicher speicher, CancellationToken ct)
    {
        if (o.Value.Aus)
        {
            return Results.NoContent();
        }

        var jetzt = zeit.Jetzt;
        if (speicher.Wind is { } w && jetzt - w.Zeit < TimeSpan.FromMinutes(15) && jetzt >= w.Zeit)
        {
            return Results.Ok(w.Wert);
        }

        var start = Zeitschritte.Start(jetzt);
        var stationen = Wetterstationen.Karte(o.Value);
        var vorhersagen = await Task.WhenAll(stationen.Select(async s => (S: s, V: await dwd.FuerAsync(s.Id, ct))));
        var liste = vorhersagen.Select(x => x.V is null
                ? new WindStationDto(x.S.Id, x.S.Name, x.S.Breite, x.S.Laenge, false, [])
                : new WindStationDto(x.S.Id, x.S.Name, x.S.Breite, x.S.Laenge, true, Werte(x.V, start, Zeitschritte.Stunden)))
            .ToList();
        var ergebnis = new WindDto(start, Zeitschritte.Stunden, vorhersagen.Select(x => x.V?.Ausgabe).Max(), liste);
        if (liste.Any(s => s.Verfuegbar))
        {
            speicher.Wind = (jetzt, ergebnis);
        }

        return Results.Ok(ergebnis);
    }
}
