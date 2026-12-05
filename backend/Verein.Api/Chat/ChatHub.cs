using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace Verein.Api.Chat;

/// <summary>
/// Echtzeit-Kanal zum Browser (nur Server → Client). Gesendet wird per REST; der Hub verteilt an die Konten der
/// Kanalmitglieder (<c>Clients.Users</c>, Benutzer-ID = Konto-ID). Eine Instanz, daher kein Backplane.
/// </summary>
[Authorize]
public sealed class ChatHub : Hub
{
    public const string Pfad = "/hubs/chat";
}
