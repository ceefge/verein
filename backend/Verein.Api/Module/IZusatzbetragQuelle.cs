using Verein.Core.Finanzen;
using Verein.Data;

namespace Verein.Api.Modulsystem;

/// <summary>
/// Beitrag eines Moduls zum Beitragslauf (Architektur 4.1): Liegeplatz, Winterlager, Arbeitsdienst-Ersatz. Der Lauf
/// fragt nur Quellen aktiver Module ab.
/// </summary>
public interface IZusatzbetragQuelle
{
    string ModulKey { get; }

    Task<IReadOnlyList<Zusatzbetrag>> BetraegeAsync(VereinDbContext db, int jahr, CancellationToken ct);
}
