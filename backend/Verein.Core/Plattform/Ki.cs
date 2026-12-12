namespace Verein.Core.Plattform;

/// <summary>
/// KI-Zugang für den Assistenten (eine Zeile, Verwaltung → KI-Assistent). Ohne Zeile oder ausgeschaltet gibt es keinen
/// Assistenten. Der API-Schlüssel liegt nur verschlüsselt vor (ASP.NET Data Protection) und verlässt den Server nie.
/// </summary>
public sealed class KiEinstellung
{
    public const int EinzigeId = 1;

    public int Id { get; set; } = EinzigeId;

    public bool Aktiv { get; set; }

    /// <summary><c>mistral</c>, <c>openai</c> oder <c>anthropic</c>.</summary>
    public string Anbieter { get; set; } = "mistral";

    /// <summary>Modellname; leer = Vorgabe des Anbieters.</summary>
    public string Modell { get; set; } = string.Empty;

    public string SchluesselGeschuetzt { get; set; } = string.Empty;

    /// <summary>Höchstens so viele Fragen je Benutzer und Tag; 0 = unbegrenzt.</summary>
    public int TagesLimit { get; set; }

    public Guid? GeaendertVon { get; set; }

    public DateTimeOffset? GeaendertAm { get; set; }
}

/// <summary>Zähler für das Tageslimit: nur Anzahl der Fragen je Konto und Tag, keine Inhalte.</summary>
public sealed class KiNutzung
{
    public Guid KontoId { get; set; }

    public DateOnly Tag { get; set; }

    public int Anfragen { get; set; }
}
