using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Anthropic;
using Anthropic.Models.Beta.Messages;

namespace Verein.Api.Ki;

/// <summary>Zugangsdaten zu einem KI-Anbieter (Schlüssel im Klartext, nur im Speicher für eine Anfrage).</summary>
public sealed record KiZugang(string Anbieter, string Modell, string Schluessel);

/// <summary>
/// Ein Chat-Anbieter für den Assistenten (wie <c>IAiClient</c> in Däsk): Systemanweisung + Frage → Antworttext. Werkzeuge
/// laufen über ein Textprotokoll („TOOL name {json}“), damit alle Anbieter gleich behandelt werden.
/// </summary>
public interface IKiClient : IDisposable
{
    string Modell { get; }

    void IDisposable.Dispose() => GC.SuppressFinalize(this);

    Task<string> AntwortAsync(string system, string frage, CancellationToken ct);
}

/// <summary>Erzeugt den Client zum Anbieter. In Tests ersetzt – kein echter Anbieter.</summary>
public interface IKiClientFabrik
{
    IKiClient Erzeugen(KiZugang zugang);
}

/// <summary>Bekannte Anbieter mit Vorgabemodell und Adresse.</summary>
public static class KiAnbieter
{
    public const string Mistral = "mistral";
    public const string OpenAi = "openai";
    public const string Anthropic = "anthropic";

    public static readonly IReadOnlyList<string> Alle = [Mistral, OpenAi, Anthropic];

    public static string Name(string anbieter) => anbieter switch
    {
        Mistral => "Mistral AI",
        OpenAi => "OpenAI",
        Anthropic => "Anthropic (Claude)",
        _ => anbieter,
    };

    /// <summary>Vorgabemodell, wenn keins eingetragen ist.</summary>
    public static string StandardModell(string anbieter) => anbieter switch
    {
        OpenAi => "gpt-5-mini",
        Anthropic => "claude-opus-5-5",
        _ => "mistral-small-latest",
    };

    public static string Modell(string anbieter, string? modell) => string.IsNullOrWhiteSpace(modell) ? StandardModell(anbieter) : modell.Trim();
}

public sealed class KiClientFabrik(IHttpClientFactory http) : IKiClientFabrik
{
    public const string HttpName = "ki";

    public IKiClient Erzeugen(KiZugang zugang)
    {
        ArgumentNullException.ThrowIfNull(zugang);
        var client = http.CreateClient(HttpName);
        return zugang.Anbieter switch
        {
            KiAnbieter.Anthropic => new AnthropicKiClient(client, zugang),
            KiAnbieter.OpenAi => new ChatCompletionsKiClient(client, zugang, new Uri("https://api.openai.com/v1/"), openAi: true),
            _ => new ChatCompletionsKiClient(client, zugang, new Uri("https://api.mistral.ai/v1/"), openAi: false),
        };
    }
}

/// <summary>Fehler des Anbieters mit kurzer Meldung (ohne Schlüssel).</summary>
public sealed class KiAnbieterException(string meldung, Exception? inner = null) : Exception(meldung, inner)
{
    public KiAnbieterException()
        : this("Fehler beim KI-Anbieter.")
    {
    }

    public KiAnbieterException(string meldung)
        : this(meldung, null)
    {
    }
}

/// <summary>Mistral und OpenAI über den <c>/chat/completions</c>-Endpunkt (HTTP, ohne SDK).</summary>
public sealed class ChatCompletionsKiClient(HttpClient http, KiZugang zugang, Uri basis, bool openAi) : IKiClient
{
    public string Modell => zugang.Modell;

    public async Task<string> AntwortAsync(string system, string frage, CancellationToken ct)
    {
        Message[] nachrichten = [new("system", system), new("user", frage)];
        // Aktuelle OpenAI-Modelle kennen nur max_completion_tokens und die Standard-Temperatur.
        object body = openAi
            ? new OpenAiRequest(zugang.Modell, nachrichten, 4000)
            : new MistralRequest(zugang.Modell, nachrichten, 0.2, 1500);
        using var req = new HttpRequestMessage(HttpMethod.Post, new Uri(basis, "chat/completions")) { Content = JsonContent.Create(body) };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", zugang.Schluessel);
        using var res = await http.SendAsync(req, ct);
        if (!res.IsSuccessStatusCode)
        {
            var text = await res.Content.ReadAsStringAsync(ct);
            throw new KiAnbieterException($"{(int)res.StatusCode} {res.ReasonPhrase}: {(text.Length > 300 ? text[..300] : text)}");
        }

        var antwort = await res.Content.ReadFromJsonAsync<Response>(ct);
        return antwort?.Choices.FirstOrDefault()?.Message.Content?.Trim() ?? string.Empty;
    }

    private sealed record Message([property: JsonPropertyName("role")] string Role, [property: JsonPropertyName("content")] string? Content);

    private sealed record OpenAiRequest(
        [property: JsonPropertyName("model")] string Model,
        [property: JsonPropertyName("messages")] IReadOnlyList<Message> Messages,
        [property: JsonPropertyName("max_completion_tokens")] int MaxCompletionTokens);

    private sealed record MistralRequest(
        [property: JsonPropertyName("model")] string Model,
        [property: JsonPropertyName("messages")] IReadOnlyList<Message> Messages,
        [property: JsonPropertyName("temperature")] double Temperature,
        [property: JsonPropertyName("max_tokens")] int MaxTokens);

    private sealed record Response([property: JsonPropertyName("choices")] List<Choice> Choices);

    private sealed record Choice([property: JsonPropertyName("message")] Message Message);
}

/// <summary>
/// Anthropic (Claude) über die Messages-API mit dem offiziellen SDK (wie in Däsk). Bei aktuellen Modellen beantwortet eine
/// Ablehnung aus Sicherheitsgründen serverseitig ein Ersatzmodell; bleibt es dabei, kommt ein Hinweis statt leerer Antwort.
/// </summary>
public sealed class AnthropicKiClient : IKiClient
{
    public void Dispose() => client.Dispose();

    // Denken ist bei aktuellen Modellen immer an und braucht Platz; die Antworten selbst sind kurz.
    private const int MaxTokens = 16000;

    private static readonly string[] MitErsatzmodell = ["claude-fable-5", "claude-opus-5", "claude-sonnet-5-5"];

    private readonly AnthropicClient client;

    public AnthropicKiClient(HttpClient http, KiZugang zugang)
    {
        ArgumentNullException.ThrowIfNull(zugang);
        Modell = zugang.Modell;
        client = new AnthropicClient { ApiKey = zugang.Schluessel, HttpClient = http };
    }

    public string Modell { get; }

    public async Task<string> AntwortAsync(string system, string frage, CancellationToken ct)
    {
        var parameter = new MessageCreateParams
        {
            Model = Modell,
            MaxTokens = MaxTokens,
            System = system,
            Messages = [new BetaUserMessageParam { Content = new List<BetaContentBlockParam> { new BetaTextBlockParam { Text = frage } } }],
        };
        if (MitErsatzmodell.Any(m => Modell.StartsWith(m, StringComparison.Ordinal)))
        {
            parameter = parameter with
            {
                Betas = ["server-side-fallback-2026-07-01"],
                Fallbacks = new List<BetaFallbackParam> { new() { Model = "claude-opus-4-8" } },
            };
        }

        BetaMessage antwort;
        try
        {
            antwort = await client.Beta.Messages.Create(parameter, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not KiAnbieterException)
        {
            throw new KiAnbieterException(ex.Message.Length > 300 ? ex.Message[..300] : ex.Message, ex);
        }

        var text = string.Join("\n", antwort.Content
            .Select(b => b.TryPickText(out var t) ? t.Text : null)
            .Where(t => !string.IsNullOrWhiteSpace(t))).Trim();
        if (text.Length == 0 && antwort.StopReason == "refusal")
        {
            return "Claude hat diese Anfrage abgelehnt.";
        }

        return text;
    }
}
