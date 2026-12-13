using System.Net;
using Verein.Api.Tiden.Karte;

namespace Verein.Tests.Unit;

public class OpenSeaMapKachelnTests
{
    [Theory]
    [InlineData(12, 2145, 1323, true)]   // Bremerhaven
    [InlineData(9, 268, 165, true)]
    [InlineData(16, 34333, 21170, true)]
    [InlineData(5, 16, 10, false)]       // zu weit draußen
    [InlineData(17, 68666, 42340, false)]
    [InlineData(12, 0, 0, false)]        // außerhalb des Gebiets
    [InlineData(12, 2400, 1323, false)]
    public void Nur_im_Gebiet_und_in_den_Zoomstufen(int z, int x, int y, bool erlaubt) =>
        Assert.Equal(erlaubt, OpenSeaMapKacheln.Erlaubt(z, x, y));

    [Fact]
    public async Task Ohne_Anmeldung_erreichbar_ausserhalb_404()
    {
        await using var app = new TestApp();
        using var client = app.CreateClient();
        var res = await client.GetAsync(new Uri("/api/tiden/karte/openseamap/12/0/0", UriKind.Relative));
        Assert.Equal(HttpStatusCode.NotFound, res.StatusCode);
    }
}
