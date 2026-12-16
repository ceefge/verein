using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Verein.Api;

namespace Verein.Tests.Unit;

/// <summary>Download der Android-App: ohne Anmeldung, aus {DatenVerzeichnis}/app/verein.apk, sonst 404.</summary>
public class AndroidAppTests
{
    [Fact]
    public async Task Apk_ohne_Anmeldung_aus_dem_Datenverzeichnis()
    {
        var dir = Path.Combine(Path.GetTempPath(), "verein-apk-" + Guid.NewGuid().ToString("N"));
        try
        {
            await using var app = new TestApp { Ersetzen = s => s.PostConfigure<AppOptions>(o => o.DatenVerzeichnis = dir) };
            var c = app.CreateClient();

            Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/api/app/verein.apk")).StatusCode);

            Directory.CreateDirectory(Path.Combine(dir, "app"));
            await File.WriteAllBytesAsync(Path.Combine(dir, "app", "verein.apk"), [0x50, 0x4b, 3, 4]);
            var res = await c.GetAsync("/api/app/verein.apk");
            Assert.Equal(HttpStatusCode.OK, res.StatusCode);
            Assert.Equal("application/vnd.android.package-archive", res.Content.Headers.ContentType?.MediaType);
            Assert.Equal("verein.apk", res.Content.Headers.ContentDisposition?.FileName);
            Assert.Equal([0x50, 0x4b, 3, 4], await res.Content.ReadAsByteArrayAsync());
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }
}
