namespace Verein.Core.Mitglieder;

/// <summary>Mitglied des Vereins – existiert auch ohne Anmeldung (z. B. aus dem Excel-Import).</summary>
public sealed class Mitglied
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    /// <summary>Fachliche Mitgliedsnummer, eindeutig.</summary>
    public int Mitgliedsnummer { get; set; }

    public required string Vorname { get; set; }

    public required string Nachname { get; set; }

    public DateOnly? Geburtsdatum { get; set; }

    public string Strasse { get; set; } = string.Empty;

    public string Plz { get; set; } = string.Empty;

    public string Ort { get; set; } = string.Empty;

    public string Email { get; set; } = string.Empty;

    public string Telefon { get; set; } = string.Empty;

    public DateOnly Eintritt { get; set; }

    /// <summary><c>null</c> = aktiv.</summary>
    public DateOnly? Austritt { get; set; }

    /// <summary>Verknüpftes Konto; <c>null</c> = ohne Anmeldung.</summary>
    public Guid? KontoId { get; set; }

    public Guid? BeitragsgruppeId { get; set; }

    /// <summary>Portraitfoto (Hauptbild) auch in Mitgliederliste und Chat zeigen; entscheidet nur das Mitglied selbst.</summary>
    public bool PortraitZeigen { get; set; } = true;

    /// <summary>Standard-Zahlweg für Rechnungen; Lastschrift nur mit gültigem, aktivem Mandat (Modul Beiträge).</summary>
    public Finanzen.Zahlweg Zahlungsweise { get; set; } = Finanzen.Zahlweg.Ueberweisung;

    public List<GruppenZugehoerigkeit> Gruppen { get; set; } = [];

    /// <summary>Optimistische Nebenläufigkeit (PostgreSQL <c>xmin</c>).</summary>
    public uint Version { get; set; }

    public string AnzeigeName => $"{Vorname} {Nachname}";

    public bool IstAktiv(DateOnly stichtag) => Eintritt <= stichtag && (Austritt is null || Austritt >= stichtag);
}

/// <summary>Allgemeine Gruppe (Jugend, Vorstand, Regatta …): Sichtbarkeit von Events, Chat-Kanäle, Verteiler.</summary>
public sealed class Gruppe
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public required string Name { get; set; }

    public string Beschreibung { get; set; } = string.Empty;
}

public sealed class GruppenZugehoerigkeit
{
    public Guid MitgliedId { get; set; }

    public Guid GruppeId { get; set; }

    public Gruppe? Gruppe { get; set; }
}
