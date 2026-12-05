using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Verein.Data;

/// <summary>Nur für <c>dotnet ef migrations</c>; zur Laufzeit konfiguriert <c>Program.cs</c> den Kontext.</summary>
public sealed class DesignTimeFactory : IDesignTimeDbContextFactory<VereinDbContext>
{
    public VereinDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<VereinDbContext>()
            .UseNpgsql("Host=localhost;Port=5535;Database=verein;Username=postgres;Password=devpassword")
            .UseSnakeCaseNamingConvention()
            .Options);
}
