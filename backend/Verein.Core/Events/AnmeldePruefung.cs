namespace Verein.Core.Events;

public enum AnmeldeErgebnisArt
{
    Angemeldet,
    Warteliste,
    Abgelehnt,
}

public sealed record AnmeldeErgebnis(AnmeldeErgebnisArt Art, string? Grund = null)
{
    public static AnmeldeErgebnis Abgelehnt(string grund) => new(AnmeldeErgebnisArt.Abgelehnt, grund);
}

/// <summary>Regeln für die Anmeldung zu einem Event – ohne Datenbank testbar.</summary>
public static class AnmeldePruefung
{
    /// <param name="ev">Das Event.</param>
    /// <param name="angemeldet">Anzahl bestätigter Anmeldungen (ohne Warteliste).</param>
    /// <param name="jetzt">Aktueller Zeitpunkt.</param>
    public static AnmeldeErgebnis Pruefe(Termin ev, int angemeldet, DateTimeOffset jetzt)
    {
        ArgumentNullException.ThrowIfNull(ev);

        if (!ev.AnmeldungMoeglich)
        {
            return AnmeldeErgebnis.Abgelehnt("Für diesen Termin ist keine Anmeldung vorgesehen.");
        }

        if (ev.Abgesagt)
        {
            return AnmeldeErgebnis.Abgelehnt("Der Termin ist abgesagt.");
        }

        if (jetzt >= ev.Beginn)
        {
            return AnmeldeErgebnis.Abgelehnt("Der Termin hat bereits begonnen.");
        }

        if (ev.Anmeldeschluss is { } schluss && jetzt > schluss)
        {
            return AnmeldeErgebnis.Abgelehnt("Der Anmeldeschluss ist vorbei.");
        }

        return ev.Teilnehmerlimit is { } limit && angemeldet >= limit
            ? new AnmeldeErgebnis(AnmeldeErgebnisArt.Warteliste)
            : new AnmeldeErgebnis(AnmeldeErgebnisArt.Angemeldet);
    }

    /// <summary>
    /// Nach einer Abmeldung: Wie viele Plätze werden frei und rücken von der Warteliste nach?
    /// </summary>
    public static int Nachruecker(Termin ev, int angemeldet, int warteliste)
    {
        ArgumentNullException.ThrowIfNull(ev);
        if (warteliste <= 0)
        {
            return 0;
        }

        return ev.Teilnehmerlimit is { } limit ? Math.Clamp(limit - angemeldet, 0, warteliste) : warteliste;
    }
}
