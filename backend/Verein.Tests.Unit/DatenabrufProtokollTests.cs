using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Verein.Api.Protokollierung;
using Verein.Core.Plattform;

namespace Verein.Tests.Unit;

public class DatenabrufProtokollTests
{
    private sealed class Stub(Func<HttpRequestMessage, HttpResponseMessage> antwort) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            Task.FromResult(antwort(request));
    }

    private sealed class Wirft : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            throw new HttpRequestException("Verbindung abgelehnt");
    }

    [Fact]
    public async Task Abruf_und_Fehler_kommen_ins_Protokoll()
    {
        await using var app = new TestApp();
        var scopes = app.Services.GetRequiredService<IServiceScopeFactory>();
        using (var http = new HttpClient(new DatenabrufProtokoll(scopes, NullLogger<DatenabrufProtokoll>.Instance)
               { InnerHandler = new Stub(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[2048]) }) }))
        {
            await http.GetAsync(new Uri("https://opendata.dwd.de/weather/local_forecasts/mos/MOSMIX_L/x.kmz"));
        }

        using (var http = new HttpClient(new DatenabrufProtokoll(scopes, NullLogger<DatenabrufProtokoll>.Instance) { InnerHandler = new Wirft() }))
        {
            await Assert.ThrowsAsync<HttpRequestException>(() => http.GetAsync(new Uri("https://overpass-api.de/api/interpreter")));
        }

        var liste = await app.MitDbAsync(db => db.Protokoll.AsNoTracking().Where(p => p.Art == ProtokollArt.Datenabruf).OrderBy(p => p.Zeit).ToListAsync());
        Assert.Equal(2, liste.Count);
        Assert.Equal("DWD", liste[0].ObjektName);
        Assert.Contains("opendata.dwd.de/weather/local_forecasts/mos/MOSMIX_L/x.kmz → 200 OK, 2 KB", liste[0].Text, StringComparison.Ordinal);
        Assert.Equal("System", liste[0].KontoName);
        Assert.Equal("OpenStreetMap (Overpass)", liste[1].ObjektName);
        Assert.Contains("Fehler", liste[1].Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Quellen_und_gekuerzte_Adresse()
    {
        Assert.Equal("Open-Meteo", DatenabrufProtokoll.Quelle(new Uri("https://marine-api.open-meteo.com/v1/marine?x=1")));
        Assert.Equal("OpenStreetMap (Overpass)", DatenabrufProtokoll.Quelle(new Uri("https://maps.mail.ru/osm/tools/overpass/api/interpreter")));
        Assert.Equal("OpenSeaMap", DatenabrufProtokoll.Quelle(new Uri("https://tiles.openseamap.org/seamark/10/1/2.png")));
        Assert.Equal("BSH", DatenabrufProtokoll.Quelle(new Uri("https://wasserstand-nordsee.bsh.de/data/x.json")));
        Assert.Equal("WSV (Pegelonline)", DatenabrufProtokoll.Quelle(new Uri("https://www.pegelonline.wsv.de/webservices/x")));
        var lang = new Uri("https://api.open-meteo.com/v1/forecast?latitude=" + string.Join(',', Enumerable.Repeat("54.123", 200)));
        Assert.True(DatenabrufProtokoll.Adresse(lang).Length < 410);
    }

    [Fact]
    public async Task Alle_Clients_ausser_KI_werden_protokolliert()
    {
        await using var app = new TestApp();
        var f = app.Services.GetServices<Microsoft.Extensions.Http.IHttpMessageHandlerBuilderFilter>();
        Assert.Contains(f, x => x is DatenabrufProtokollFilter);
        Assert.Contains(Verein.Api.Ki.KiClientFabrik.HttpName, DatenabrufProtokollFilter.Ausgenommen);
        await Task.CompletedTask;
    }
}
