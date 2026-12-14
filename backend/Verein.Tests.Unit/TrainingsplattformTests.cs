using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Verein.Api.Plattform;
using Verein.Core.Plattform;

namespace Verein.Tests.Unit;

public class TrainingsplattformTests
{
    private const string Geheimnis = "abcdefghijklmnopqrstuvwxyz0123456789ABCDEF";

    [Fact]
    public void Token_ist_signiert_kurz_gueltig_und_faelschungssicher()
    {
        var jetzt = DateTimeOffset.UtcNow;
        var id = Guid.NewGuid();
        var t = Trainingsplattform.Token(Geheimnis, id, "anna@verein.test", "Anna Muster", jetzt);
        var n = Trainingsplattform.Pruefen(Geheimnis, t, jetzt);
        Assert.NotNull(n);
        Assert.Equal("anna@verein.test", n.Email);
        Assert.Equal("Anna Muster", n.Name);
        Assert.Equal(id.ToString(), n.Sub);
        Assert.Equal(120, n.Exp - n.Iat);
        Assert.Null(Trainingsplattform.Pruefen("falsches-geheimnis-falsches-geheimnis", t, jetzt));
        Assert.Null(Trainingsplattform.Pruefen(Geheimnis, t, jetzt.AddMinutes(3)));
        var teile = t.Split('.');
        var gefaelscht = Microsoft.AspNetCore.WebUtilities.WebEncoders.Base64UrlEncode(System.Text.Encoding.UTF8.GetBytes(
            System.Text.Encoding.UTF8.GetString(Microsoft.AspNetCore.WebUtilities.WebEncoders.Base64UrlDecode(teile[0])).Replace("anna@", "admin@", StringComparison.Ordinal)));
        Assert.Null(Trainingsplattform.Pruefen(Geheimnis, gefaelscht + "." + teile[1], jetzt));
    }

    [Fact]
    public void Adresse_wird_vereinheitlicht()
    {
        Assert.Equal("https://training.example.org", Trainingsplattform.Adresse(" https://training.example.org/ "));
        Assert.Equal("https://x.de/training", Trainingsplattform.Adresse("https://x.de/training/"));
        Assert.Null(Trainingsplattform.Adresse("ftp://x.de"));
        Assert.Null(Trainingsplattform.Adresse("https://x.de/?a=1"));
        Assert.Null(Trainingsplattform.Adresse("training.example.org"));
    }

    [Fact]
    public async Task Einrichten_und_Absprung_mit_Token_im_Fragment()
    {
        await using var app = new TestApp();
        var admin = app.Als(await app.KontoAsync(), Rechte.SystemModule);
        var mitgliedId = await app.KontoAsync("anna@verein.test", "Anna Muster");
        var mitglied = app.Als(mitgliedId);

        Assert.False((await mitglied.GetFromJsonAsync<Trainingsplattform.StatusDto>("/api/training/status"))!.Aktiv);
        Assert.Equal(HttpStatusCode.Conflict, (await mitglied.PostAsync("/api/training/absprung", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await mitglied.GetAsync("/api/verwaltung/training")).StatusCode);

        // Einschalten ohne Geheimnis geht nicht.
        var ohne = await admin.PutAsJsonAsync("/api/verwaltung/training", new Trainingsplattform.EinstellungRequest(true, "https://training.example.org/", null, false));
        Assert.Equal(HttpStatusCode.BadRequest, ohne.StatusCode);

        var r = await admin.PutAsJsonAsync("/api/verwaltung/training", new Trainingsplattform.EinstellungRequest(true, "https://training.example.org/", Geheimnis, false));
        r.EnsureSuccessStatusCode();
        var e = await r.Content.ReadFromJsonAsync<Trainingsplattform.EinstellungDto>();
        Assert.True(e!.GeheimnisGesetzt);
        Assert.Equal("https://training.example.org", e.Url);
        Assert.DoesNotContain(Geheimnis, await (await admin.GetAsync("/api/verwaltung/training")).Content.ReadAsStringAsync(), StringComparison.Ordinal);

        Assert.True((await mitglied.GetFromJsonAsync<Trainingsplattform.StatusDto>("/api/training/status"))!.Aktiv);
        var a = await (await mitglied.PostAsync("/api/training/absprung", null)).Content.ReadFromJsonAsync<Trainingsplattform.AbsprungDto>();
        Assert.StartsWith("https://training.example.org/sso#token=", a!.Url, StringComparison.Ordinal);
        var n = Trainingsplattform.Pruefen(Geheimnis, a.Url[(a.Url.IndexOf('=', StringComparison.Ordinal) + 1)..], DateTimeOffset.UtcNow);
        Assert.Equal("anna@verein.test", n!.Email);
        Assert.Equal(mitgliedId.ToString(), n.Sub);
        Assert.True(await app.MitDbAsync(db => db.Protokoll.AnyAsync(p => p.ObjektTyp == "Trainingsplattform" && p.ObjektId == mitgliedId)));
    }
}
