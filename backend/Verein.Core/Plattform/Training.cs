namespace Verein.Core.Plattform;

/// <summary>
/// Absprung zur Trainingsplattform (OnlineTraining): Adresse und gemeinsames Geheimnis für das signierte Anmelde-Token.
/// Eine einzige Zeile.
/// </summary>
public sealed class TrainingEinstellung
{
    public const int EinzigeId = 1;

    public int Id { get; set; } = EinzigeId;

    public bool Aktiv { get; set; }

    /// <summary>Adresse der Plattform, z. B. <c>https://training.example.org</c> (ohne abschließenden Schrägstrich).</summary>
    public string Url { get; set; } = string.Empty;

    /// <summary>Gemeinsames Geheimnis (HMAC-SHA256), mit Data Protection verschlüsselt.</summary>
    public string GeheimnisGeschuetzt { get; set; } = string.Empty;

    public Guid? GeaendertVon { get; set; }

    public DateTimeOffset? GeaendertAm { get; set; }
}
