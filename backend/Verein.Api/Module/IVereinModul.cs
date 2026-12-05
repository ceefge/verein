namespace Verein.Api.Modulsystem;

/// <summary>
/// Ein abschaltbares Fachmodul der Vereinsverwaltung (Architektur, Abschnitt 4.1). Endpunkte liegen unter
/// <c>/api/{Key}</c>; ist das Modul aus, antworten sie mit 404. Daten bleiben beim Abschalten erhalten.
/// </summary>
public interface IVereinModul
{
    string Key { get; }

    string Name { get; }

    IReadOnlyList<string> DependsOn => [];

    /// <summary>Nicht abschaltbar (nur „mitglieder“).</summary>
    bool AlwaysOn => false;

    void AddServices(IServiceCollection services) { }

    void MapEndpoints(RouteGroupBuilder group);
}
