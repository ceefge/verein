using Microsoft.EntityFrameworkCore;
using Verein.Core.Chat;
using Verein.Core.Events;
using Verein.Core.Mitglieder;
using Verein.Core.Plattform;

namespace Verein.Data;

/// <summary>
/// Eine Datenbank, ein Schema je Modul (<c>platform</c>, <c>mitglieder</c>, <c>events</c>, <c>chat</c>).
/// Tabellen und Spalten in <c>snake_case</c>.
/// </summary>
public sealed class VereinDbContext(DbContextOptions<VereinDbContext> options) : DbContext(options)
{
    public DbSet<Konto> Konten => Set<Konto>();
    public DbSet<Rolle> Rollen => Set<Rolle>();
    public DbSet<KontoRolle> KontoRollen => Set<KontoRolle>();
    public DbSet<AuthToken> AuthTokens => Set<AuthToken>();
    public DbSet<ModulEinstellung> ModulEinstellungen => Set<ModulEinstellung>();

    public DbSet<Mitglied> Mitglieder => Set<Mitglied>();
    public DbSet<Gruppe> Gruppen => Set<Gruppe>();
    public DbSet<GruppenZugehoerigkeit> GruppenZugehoerigkeiten => Set<GruppenZugehoerigkeit>();

    public DbSet<Termin> Termine => Set<Termin>();
    public DbSet<Anmeldung> Anmeldungen => Set<Anmeldung>();

    public DbSet<Kanal> Kanaele => Set<Kanal>();
    public DbSet<KanalMitglied> KanalMitglieder => Set<KanalMitglied>();
    public DbSet<Nachricht> Nachrichten => Set<Nachricht>();

    /// <summary>Npgsql speichert <c>timestamptz</c> nur mit Offset 0: alle Zeitpunkte vor dem Schreiben nach UTC.</summary>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);
        configurationBuilder.Properties<DateTimeOffset>().HaveConversion<UtcConverter>();
    }

    private sealed class UtcConverter() : Microsoft.EntityFrameworkCore.Storage.ValueConversion.ValueConverter<DateTimeOffset, DateTimeOffset>(
        v => v.ToUniversalTime(), v => v);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);
        modelBuilder.HasPostgresExtension("pg_trgm");

        Plattform(modelBuilder);
        MitgliederModell(modelBuilder);
        EventsModell(modelBuilder);
        ChatModell(modelBuilder);
    }

    private static void Plattform(ModelBuilder b)
    {
        b.Entity<Konto>(e =>
        {
            e.ToTable("konten", "platform");
            e.HasIndex(x => x.Email).IsUnique();
            e.Property(x => x.Email).HasMaxLength(320);
            e.Property(x => x.Name).HasMaxLength(200);
            e.HasMany(x => x.Rollen).WithOne().HasForeignKey(x => x.KontoId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<Rolle>(e =>
        {
            e.ToTable("rollen", "platform");
            e.HasIndex(x => x.Name).IsUnique();
            e.Property(x => x.Name).HasMaxLength(100);
        });
        b.Entity<KontoRolle>(e =>
        {
            e.ToTable("konto_rollen", "platform");
            e.HasKey(x => new { x.KontoId, x.RolleId });
            e.HasOne(x => x.Rolle).WithMany().HasForeignKey(x => x.RolleId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<AuthToken>(e =>
        {
            e.ToTable("auth_tokens", "platform");
            e.HasIndex(x => x.TokenHash).IsUnique();
            e.HasIndex(x => x.KontoId);
            e.HasOne<Konto>().WithMany().HasForeignKey(x => x.KontoId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<ModulEinstellung>(e =>
        {
            e.ToTable("module_einstellungen", "platform");
            e.HasKey(x => x.Key);
            e.Property(x => x.Key).HasMaxLength(50);
        });
    }

    private static void MitgliederModell(ModelBuilder b)
    {
        b.Entity<Mitglied>(e =>
        {
            e.ToTable("mitglieder", "mitglieder");
            e.HasIndex(x => x.Mitgliedsnummer).IsUnique();
            e.HasIndex(x => x.KontoId).IsUnique().HasFilter("konto_id IS NOT NULL");
            e.Property(x => x.Vorname).HasMaxLength(100);
            e.Property(x => x.Nachname).HasMaxLength(100);
            e.Property(x => x.Email).HasMaxLength(320);
            e.Property(x => x.Version).IsRowVersion();
            e.Ignore(x => x.AnzeigeName);
            // Unscharfe Namenssuche (pg_trgm), schnell auch bei 20.000 Einträgen.
            e.HasIndex(x => new { x.Nachname, x.Vorname }).HasMethod("gin").HasOperators("gin_trgm_ops", "gin_trgm_ops");
            e.HasOne<Konto>().WithMany().HasForeignKey(x => x.KontoId).OnDelete(DeleteBehavior.SetNull);
            e.HasMany(x => x.Gruppen).WithOne().HasForeignKey(x => x.MitgliedId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<Gruppe>(e =>
        {
            e.ToTable("gruppen", "mitglieder");
            e.HasIndex(x => x.Name).IsUnique();
            e.Property(x => x.Name).HasMaxLength(100);
        });
        b.Entity<GruppenZugehoerigkeit>(e =>
        {
            e.ToTable("gruppen_zugehoerigkeiten", "mitglieder");
            e.HasKey(x => new { x.MitgliedId, x.GruppeId });
            e.HasOne(x => x.Gruppe).WithMany().HasForeignKey(x => x.GruppeId).OnDelete(DeleteBehavior.Cascade);
        });
    }

    private static void EventsModell(ModelBuilder b)
    {
        b.Entity<Termin>(e =>
        {
            e.ToTable("termine", "events");
            e.HasIndex(x => new { x.Beginn, x.Ende });
            e.HasIndex(x => x.SerieId);
            e.Property(x => x.Titel).HasMaxLength(200);
            e.Property(x => x.Ort).HasMaxLength(200);
            e.Property(x => x.Kategorie).HasMaxLength(50);
            e.Property(x => x.Version).IsRowVersion();
            e.HasOne<Gruppe>().WithMany().HasForeignKey(x => x.GruppeId).OnDelete(DeleteBehavior.SetNull);
        });
        b.Entity<Anmeldung>(e =>
        {
            e.ToTable("anmeldungen", "events");
            e.HasIndex(x => new { x.TerminId, x.KontoId }).IsUnique();
            e.Property(x => x.Kommentar).HasMaxLength(500);
            e.HasOne<Termin>().WithMany().HasForeignKey(x => x.TerminId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Konto>().WithMany().HasForeignKey(x => x.KontoId).OnDelete(DeleteBehavior.Cascade);
        });
    }

    private static void ChatModell(ModelBuilder b)
    {
        b.Entity<Kanal>(e =>
        {
            e.ToTable("kanaele", "chat");
            e.HasIndex(x => new { x.Art, x.BezugId });
            e.Property(x => x.Name).HasMaxLength(200);
        });
        b.Entity<KanalMitglied>(e =>
        {
            e.ToTable("kanal_mitglieder", "chat");
            e.HasKey(x => new { x.KanalId, x.KontoId });
            e.HasIndex(x => x.KontoId);
            e.HasOne<Kanal>().WithMany().HasForeignKey(x => x.KanalId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Konto>().WithMany().HasForeignKey(x => x.KontoId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<Nachricht>(e =>
        {
            e.ToTable("nachrichten", "chat");
            // Paging je Kanal über die sortierbare UUIDv7.
            e.HasIndex(x => new { x.KanalId, x.Id });
            e.Property(x => x.Text).HasMaxLength(Nachricht.MaxLaenge);
            e.HasOne<Kanal>().WithMany().HasForeignKey(x => x.KanalId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Konto>().WithMany().HasForeignKey(x => x.KontoId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
