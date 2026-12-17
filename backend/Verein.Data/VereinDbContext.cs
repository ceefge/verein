using Microsoft.EntityFrameworkCore;
using Verein.Core.Arbeitsdienst;
using Verein.Core.Chat;
using Verein.Core.Events;
using Verein.Core.Finanzen;
using Verein.Core.Hafen;
using Verein.Core.Kassenbuch;
using Verein.Core.Mitglieder;
using Verein.Core.Plattform;
using Verein.Core.Schluessel;
using Verein.Core.Tiden;

namespace Verein.Data;

/// <summary>
/// Eine Datenbank, ein Schema je Modul (<c>platform</c>, <c>mitglieder</c>, <c>events</c>, <c>chat</c>, <c>finanzen</c>,
/// <c>arbeitsdienst</c>, <c>hafen</c>, <c>tiden</c>, <c>kassenbuch</c>).
/// Tabellen und Spalten in <c>snake_case</c>.
/// </summary>
public sealed class VereinDbContext(DbContextOptions<VereinDbContext> options) : DbContext(options)
{
    public DbSet<Konto> Konten => Set<Konto>();
    public DbSet<Rolle> Rollen => Set<Rolle>();
    public DbSet<KontoRolle> KontoRollen => Set<KontoRolle>();
    public DbSet<AuthToken> AuthTokens => Set<AuthToken>();
    public DbSet<KennwortReset> KennwortResets => Set<KennwortReset>();
    public DbSet<ModulEinstellung> ModulEinstellungen => Set<ModulEinstellung>();
    public DbSet<MailAusgang> MailAusgang => Set<MailAusgang>();
    public DbSet<MailAnhang> MailAnhaenge => Set<MailAnhang>();
    public DbSet<MailEinstellung> MailEinstellungen => Set<MailEinstellung>();

    public DbSet<SignalEinstellung> SignalEinstellungen => Set<SignalEinstellung>();
    public DbSet<KiEinstellung> KiEinstellungen => Set<KiEinstellung>();

    public DbSet<TrainingEinstellung> TrainingEinstellungen => Set<TrainingEinstellung>();
    public DbSet<KiNutzung> KiNutzung => Set<KiNutzung>();
    public DbSet<Kommentar> Kommentare => Set<Kommentar>();
    public DbSet<ProtokollEintrag> Protokoll => Set<ProtokollEintrag>();
    public DbSet<Anmeldesperre> Anmeldesperren => Set<Anmeldesperre>();
    public DbSet<ProtokollEinstellung> ProtokollEinstellungen => Set<ProtokollEinstellung>();
    public DbSet<Rechtstext> Rechtstexte => Set<Rechtstext>();
    public DbSet<Bild> Bilder => Set<Bild>();

    public DbSet<Mitglied> Mitglieder => Set<Mitglied>();
    public DbSet<Gruppe> Gruppen => Set<Gruppe>();
    public DbSet<GruppenZugehoerigkeit> GruppenZugehoerigkeiten => Set<GruppenZugehoerigkeit>();
    public DbSet<MitgliedEreignis> Ereignisse => Set<MitgliedEreignis>();
    public DbSet<Beitragsgruppe> Beitragsgruppen => Set<Beitragsgruppe>();

    public DbSet<Sollbuchung> Sollbuchungen => Set<Sollbuchung>();
    public DbSet<Zahlung> Zahlungen => Set<Zahlung>();
    public DbSet<Rechnung> Rechnungen => Set<Rechnung>();
    public DbSet<Nummernkreis> Nummernkreise => Set<Nummernkreis>();
    public DbSet<Lastschriftmandat> Lastschriftmandate => Set<Lastschriftmandat>();
    public DbSet<BankEinstellung> BankEinstellungen => Set<BankEinstellung>();
    public DbSet<Lastschrifteinzug> Lastschrifteinzuege => Set<Lastschrifteinzug>();
    public DbSet<EinzugPosten> EinzugPosten => Set<EinzugPosten>();

    public DbSet<Arbeitseinsatz> Arbeitseinsaetze => Set<Arbeitseinsatz>();
    public DbSet<Stundenzettel> Stundenzettel => Set<Stundenzettel>();
    public DbSet<TerminEinladung> TerminEinladungen => Set<TerminEinladung>();
    public DbSet<Mahnung> Mahnungen => Set<Mahnung>();
    public DbSet<MahnPosition> MahnPositionen => Set<MahnPosition>();
    public DbSet<MahnEinstellung> MahnEinstellungen => Set<MahnEinstellung>();

    public DbSet<Bereich> Bereiche => Set<Bereich>();
    public DbSet<Platz> Plaetze => Set<Platz>();
    public DbSet<Boot> Boote => Set<Boot>();
    public DbSet<BootVersicherung> BootVersicherungen => Set<BootVersicherung>();
    public DbSet<Bootsmann> Bootsleute => Set<Bootsmann>();
    public DbSet<BootEreignis> BootEreignisse => Set<BootEreignis>();
    public DbSet<Mitfahrt> Mitfahrten => Set<Mitfahrt>();
    public DbSet<BootPosition> BootPositionen => Set<BootPosition>();

    public DbSet<Reservierung> Reservierungen => Set<Reservierung>();

    public DbSet<BootAnhang> BootAnhaenge => Set<BootAnhang>();

    public DbSet<BootDatei> BootDateien => Set<BootDatei>();
    public DbSet<Schaden> Schaeden => Set<Schaden>();

    public DbSet<Tarifstufe> Tarifstufen => Set<Tarifstufe>();
    public DbSet<Belegung> Belegungen => Set<Belegung>();
    public DbSet<Wartelisteneintrag> Warteliste => Set<Wartelisteneintrag>();

    public DbSet<Tor> Tore => Set<Tor>();
    public DbSet<Schliessmittel> Schliessmittelbestand => Set<Schliessmittel>();
    public DbSet<SchliessmittelTor> SchliessmittelTore => Set<SchliessmittelTor>();
    public DbSet<SchluesselAusgabe> SchluesselAusgaben => Set<SchluesselAusgabe>();

    public DbSet<Kassenbuchung> Kassenbuchungen => Set<Kassenbuchung>();
    public DbSet<Kassenzaehlung> Kassenzaehlungen => Set<Kassenzaehlung>();
    public DbSet<KassenBeleg> KassenBelege => Set<KassenBeleg>();
    public DbSet<KassenKategorie> KassenKategorien => Set<KassenKategorie>();
    public DbSet<KassenFestschreibung> KassenFestschreibungen => Set<KassenFestschreibung>();

    public DbSet<TidePegel> TidePegel => Set<TidePegel>();
    public DbSet<TideAstroWert> TideAstro => Set<TideAstroWert>();
    public DbSet<Ort> Orte => Set<Ort>();
    public DbSet<OrtEintrag> OrtEintraege => Set<OrtEintrag>();
    public DbSet<OrtFoto> OrtFotos => Set<OrtFoto>();
    public DbSet<SchleuseInfo> SchleusenInfos => Set<SchleuseInfo>();

    public DbSet<Termin> Termine => Set<Termin>();
    public DbSet<Anmeldung> Anmeldungen => Set<Anmeldung>();

    public DbSet<Kanal> Kanaele => Set<Kanal>();
    public DbSet<KanalMitglied> KanalMitglieder => Set<KanalMitglied>();
    public DbSet<Nachricht> Nachrichten => Set<Nachricht>();
    public DbSet<NachrichtAnhang> NachrichtAnhaenge => Set<NachrichtAnhang>();
    public DbSet<NachrichtReaktion> NachrichtReaktionen => Set<NachrichtReaktion>();

    /// <summary>Npgsql speichert <c>timestamptz</c> nur mit Offset 0: alle Zeitpunkte vor dem Schreiben nach UTC.</summary>
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        ArgumentNullException.ThrowIfNull(configurationBuilder);
        configurationBuilder.Properties<DateTimeOffset>().HaveConversion<UtcConverter>();
        configurationBuilder.Properties<decimal>().HavePrecision(12, 2);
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
        FinanzenModell(modelBuilder);
        ArbeitsdienstModell(modelBuilder);
        HafenModell(modelBuilder);
        SchluesselModell(modelBuilder);
        KassenbuchModell(modelBuilder);
    }

    private static void KassenbuchModell(ModelBuilder b)
    {
        b.Entity<Kassenbuchung>(e =>
        {
            e.ToTable("buchungen", "kassenbuch");
            e.HasIndex(x => new { x.Jahr, x.Nummer }).IsUnique();
            e.HasIndex(x => x.Datum);
            e.Property(x => x.Art).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => x.KategorieId);
            e.HasOne<KassenKategorie>().WithMany().HasForeignKey(x => x.KategorieId).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Text).HasMaxLength(Kassenbuchung.MaxText);
            e.Property(x => x.BelegNr).HasMaxLength(Kassenbuchung.MaxBelegNr);
            e.Property(x => x.Version).IsRowVersion();
            e.HasOne<Kassenbuchung>().WithMany().HasForeignKey(x => x.StornoVonId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Kassenbuchung>().WithMany().HasForeignKey(x => x.StorniertDurchId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Konto>().WithMany().HasForeignKey(x => x.ErfasstVon).OnDelete(DeleteBehavior.SetNull);
        });
        b.Entity<Kassenzaehlung>(e =>
        {
            e.ToTable("zaehlungen", "kassenbuch");
            e.HasIndex(x => x.Datum);
            e.Property(x => x.Bemerkung).HasMaxLength(Kassenzaehlung.MaxBemerkung);
            e.HasOne<Konto>().WithMany().HasForeignKey(x => x.ErfasstVon).OnDelete(DeleteBehavior.SetNull);
        });
        b.Entity<KassenKategorie>(e =>
        {
            e.ToTable("kategorien", "kassenbuch");
            e.HasIndex(x => new { x.Art, x.Name }).IsUnique();
            e.Property(x => x.Art).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Name).HasMaxLength(KassenKategorie.MaxName);
        });
        b.Entity<KassenFestschreibung>(e =>
        {
            e.ToTable("festschreibungen", "kassenbuch");
            e.HasIndex(x => x.Bis);
            e.HasOne<Konto>().WithMany().HasForeignKey(x => x.ErfasstVon).OnDelete(DeleteBehavior.SetNull);
        });
        b.Entity<KassenBeleg>(e =>
        {
            e.ToTable("belege", "kassenbuch");
            e.HasIndex(x => x.BuchungId);
            e.Property(x => x.Dateiname).HasMaxLength(KassenBeleg.MaxDateiname);
            e.Property(x => x.MimeTyp).HasMaxLength(100);
            e.Property(x => x.Sha256).HasMaxLength(64);
            // Buchungen werden nie gelöscht; Restrict schützt die Belege zusätzlich.
            e.HasOne<Kassenbuchung>().WithMany().HasForeignKey(x => x.BuchungId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Konto>().WithMany().HasForeignKey(x => x.HochgeladenVon).OnDelete(DeleteBehavior.SetNull);
        });
    }

    private static void SchluesselModell(ModelBuilder b)
    {
        b.Entity<Tor>(e =>
        {
            e.ToTable("tore", "schluessel");
            e.HasIndex(x => x.Name).IsUnique();
            e.Property(x => x.Name).HasMaxLength(Tor.MaxName);
            e.Property(x => x.Beschreibung).HasMaxLength(Tor.MaxBeschreibung);
        });
        b.Entity<Schliessmittel>(e =>
        {
            e.ToTable("schliessmittel", "schluessel");
            e.HasIndex(x => x.Nummer).IsUnique().HasFilter("nummer <> ''");
            e.Property(x => x.Nummer).HasMaxLength(Schliessmittel.MaxNummer);
            e.Property(x => x.Bezeichnung).HasMaxLength(Schliessmittel.MaxBezeichnung);
            e.Property(x => x.Bemerkung).HasMaxLength(Schliessmittel.MaxBemerkung);
            e.Property(x => x.Art).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        });
        b.Entity<SchliessmittelTor>(e =>
        {
            e.ToTable("schliessmittel_tore", "schluessel");
            e.HasIndex(x => new { x.SchliessmittelId, x.TorId }).IsUnique();
            e.HasIndex(x => x.TorId);
            e.HasOne<Schliessmittel>().WithMany().HasForeignKey(x => x.SchliessmittelId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Tor>().WithMany().HasForeignKey(x => x.TorId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<SchluesselAusgabe>(e =>
        {
            e.ToTable("ausgaben", "schluessel");
            e.HasIndex(x => new { x.SchliessmittelId, x.Von });
            e.HasIndex(x => x.MitgliedId);
            e.Property(x => x.Bemerkung).HasMaxLength(SchluesselAusgabe.MaxBemerkung);
            e.HasOne<Schliessmittel>().WithMany().HasForeignKey(x => x.SchliessmittelId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Mitglied>().WithMany().HasForeignKey(x => x.MitgliedId).OnDelete(DeleteBehavior.Cascade);
        });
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
            e.Property(x => x.ChatMail).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.ChatWeg).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.SignalNummer).HasMaxLength(20);
            e.Property(x => x.SignalCodeHash).HasMaxLength(64);
            e.Property(x => x.TidenHafen).HasMaxLength(100);
        });
        b.Entity<MailAusgang>(e =>
        {
            e.ToTable("mail_ausgang", "platform");
            e.HasIndex(x => new { x.Status, x.NaechsterVersuch });
            e.HasIndex(x => x.BezugId);
            e.Property(x => x.An).HasMaxLength(320);
            e.Property(x => x.AnName).HasMaxLength(200);
            e.Property(x => x.Betreff).HasMaxLength(300);
            e.Property(x => x.Anlass).HasMaxLength(30);
            e.Property(x => x.Fehler).HasMaxLength(1000);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Kanal).HasConversion<string>().HasMaxLength(10);
            e.HasMany(x => x.Anhaenge).WithOne().HasForeignKey(x => x.MailId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<Kommentar>(e =>
        {
            e.ToTable("kommentare", "platform");
            e.HasIndex(x => new { x.Thema, x.ErstelltAm });
            e.Property(x => x.Thema).HasMaxLength(Kommentar.MaxThema);
            e.Property(x => x.Text).HasMaxLength(Kommentar.MaxText);
            e.HasOne<Konto>().WithMany().HasForeignKey(x => x.KontoId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Kommentar>().WithMany().HasForeignKey(x => x.ElternId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<MailAnhang>(e =>
        {
            e.ToTable("mail_anhaenge", "platform");
            e.Property(x => x.Dateiname).HasMaxLength(200);
            e.Property(x => x.MimeTyp).HasMaxLength(100);
        });
        b.Entity<Rolle>(e =>
        {
            e.ToTable("rollen", "platform");
            e.HasIndex(x => x.Name).IsUnique();
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.Version).IsRowVersion();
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
        b.Entity<KennwortReset>(e =>
        {
            e.ToTable("kennwort_resets", "platform");
            e.HasIndex(x => x.TokenHash).IsUnique();
            e.HasIndex(x => new { x.KontoId, x.ErstelltAm });
            e.Property(x => x.TokenHash).HasMaxLength(64);
            e.HasOne<Konto>().WithMany().HasForeignKey(x => x.KontoId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<ModulEinstellung>(e =>
        {
            e.ToTable("module_einstellungen", "platform");
            e.HasKey(x => x.Key);
            e.Property(x => x.Key).HasMaxLength(50);
        });
        b.Entity<ProtokollEintrag>(e =>
        {
            e.ToTable("protokoll", "platform");
            e.HasIndex(x => x.Zeit).IsDescending();
            e.HasIndex(x => new { x.ObjektTyp, x.ObjektId, x.Zeit });
            e.HasIndex(x => new { x.BezugTyp, x.BezugId, x.Zeit });
            e.HasIndex(x => new { x.Bezug2Typ, x.Bezug2Id, x.Zeit });
            e.HasIndex(x => new { x.KontoId, x.Zeit });
            e.HasIndex(x => new { x.Ip, x.Art, x.Zeit });
            e.HasIndex(x => x.Text).HasMethod("gin").HasOperators("gin_trgm_ops");
            e.HasIndex(x => x.ObjektName).HasMethod("gin").HasOperators("gin_trgm_ops");
            e.Property(x => x.KontoName).HasMaxLength(ProtokollEintrag.MaxName);
            e.Property(x => x.KontoRolle).HasMaxLength(ProtokollEintrag.MaxName);
            e.Property(x => x.ObjektTyp).HasMaxLength(60);
            e.Property(x => x.ObjektName).HasMaxLength(ProtokollEintrag.MaxName);
            e.Property(x => x.BezugTyp).HasMaxLength(60);
            e.Property(x => x.Bezug2Typ).HasMaxLength(60);
            e.Property(x => x.Text).HasMaxLength(ProtokollEintrag.MaxText);
            e.Property(x => x.Ip).HasMaxLength(64);
            e.Property(x => x.Aenderungen).HasColumnType("jsonb");
            e.Property(x => x.Art).HasConversion<string>().HasMaxLength(30);
        });
        b.Entity<Anmeldesperre>(e =>
        {
            e.ToTable("anmeldesperren", "platform");
            e.HasIndex(x => new { x.Art, x.Schluessel, x.Bis });
            e.Property(x => x.Schluessel).HasMaxLength(64);
            e.Property(x => x.Bezeichnung).HasMaxLength(320);
            e.Property(x => x.Grund).HasMaxLength(300);
            e.Property(x => x.Art).HasConversion<string>().HasMaxLength(10);
        });
        b.Entity<ProtokollEinstellung>(e =>
        {
            e.ToTable("protokoll_einstellungen", "platform");
            e.Property(x => x.Id).ValueGeneratedNever();
        });
        b.Entity<TrainingEinstellung>(e =>
        {
            e.ToTable("training_einstellungen", "platform");
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.Url).HasMaxLength(500);
            e.Property(x => x.GeheimnisGeschuetzt).HasMaxLength(4000);
        });
        b.Entity<KiEinstellung>(e =>
        {
            e.ToTable("ki_einstellungen", "platform");
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.Anbieter).HasMaxLength(20);
            e.Property(x => x.Modell).HasMaxLength(100);
            e.Property(x => x.SchluesselGeschuetzt).HasMaxLength(4000);
        });
        b.Entity<KiNutzung>(e =>
        {
            e.ToTable("ki_nutzung", "platform");
            e.HasKey(x => new { x.KontoId, x.Tag });
            e.HasOne<Konto>().WithMany().HasForeignKey(x => x.KontoId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<MailEinstellung>(e =>
        {
            e.ToTable("mail_einstellungen", "platform");
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.Host).HasMaxLength(255);
            e.Property(x => x.Benutzer).HasMaxLength(320);
            e.Property(x => x.KennwortGeschuetzt).HasMaxLength(4000);
            e.Property(x => x.Von).HasMaxLength(320);
            e.Property(x => x.VonName).HasMaxLength(200);
        });
        b.Entity<SignalEinstellung>(e =>
        {
            e.ToTable("signal_einstellungen", "platform");
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.Url).HasMaxLength(500);
            e.Property(x => x.Absender).HasMaxLength(20);
        });
        b.Entity<TidePegel>(e =>
        {
            e.ToTable("pegel", "tiden");
            e.Property(x => x.Id).HasMaxLength(80);
            e.Property(x => x.Name).HasMaxLength(120);
            e.Property(x => x.Revier).HasMaxLength(80);
            e.Property(x => x.PegelNummer).HasMaxLength(20);
            e.Property(x => x.BshEreignisse).HasColumnType("jsonb");
            e.Property(x => x.Modell).HasColumnType("jsonb");
            e.Property(x => x.Kurve).HasColumnType("jsonb");
            e.Property(x => x.Ereignisarchiv).HasColumnType("jsonb");
            e.Property(x => x.Mondmodell).HasColumnType("jsonb");
            e.Property(x => x.ModellQuelle).HasMaxLength(20);
            e.Property(x => x.BshText).HasMaxLength(2000);
            e.Property(x => x.Fehler).HasMaxLength(500);
        });
        b.Entity<TideAstroWert>(e =>
        {
            e.ToTable("astro", "tiden");
            e.HasKey(x => new { x.PegelId, x.Zeit });
            e.Property(x => x.PegelId).HasMaxLength(80);
        });
        b.Entity<SchleuseInfo>(e =>
        {
            e.ToTable("schleusen_infos", "tiden");
            e.HasKey(x => x.Schluessel);
            e.Property(x => x.Schluessel).HasMaxLength(SchleuseInfo.MaxSchluessel);
            e.Property(x => x.Name).HasMaxLength(SchleuseInfo.MaxSchluessel);
            e.Property(x => x.Ukw).HasMaxLength(SchleuseInfo.MaxKurz);
            e.Property(x => x.Telefon).HasMaxLength(SchleuseInfo.MaxKurz);
            e.Property(x => x.Zeiten).HasMaxLength(SchleuseInfo.MaxZeiten);
            e.Property(x => x.Hinweis).HasMaxLength(SchleuseInfo.MaxHinweis);
            e.Property(x => x.Quelle).HasMaxLength(SchleuseInfo.MaxQuelle);
            e.HasOne<Konto>().WithMany().HasForeignKey(x => x.GeaendertVon).OnDelete(DeleteBehavior.SetNull);
        });
        b.Entity<Ort>(e =>
        {
            e.ToTable("orte", "tiden");
            e.HasIndex(x => new { x.Oeffentlich, x.KontoId });
            e.Property(x => x.Name).HasMaxLength(Ort.MaxName);
            e.Property(x => x.Kategorie).HasConversion<string>().HasMaxLength(20);
            e.HasOne<Konto>().WithMany().HasForeignKey(x => x.KontoId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<OrtEintrag>(e =>
        {
            e.ToTable("ort_eintraege", "tiden");
            e.HasIndex(x => new { x.OrtId, x.Zeit });
            e.Property(x => x.Text).HasMaxLength(OrtEintrag.MaxText);
            e.Property(x => x.BootName).HasMaxLength(Nachricht.MaxBootName);
            e.HasOne<Ort>().WithMany().HasForeignKey(x => x.OrtId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Konto>().WithMany().HasForeignKey(x => x.KontoId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Boot>().WithMany().HasForeignKey(x => x.BootId).OnDelete(DeleteBehavior.SetNull);
        });
        b.Entity<OrtFoto>(e =>
        {
            e.ToTable("ort_fotos", "tiden");
            e.HasIndex(x => new { x.EintragId, x.Nr });
            e.Property(x => x.MimeTyp).HasMaxLength(40);
            e.Property(x => x.Dateiname).HasMaxLength(200);
            e.HasOne<OrtEintrag>().WithMany().HasForeignKey(x => x.EintragId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<Bild>(e =>
        {
            e.ToTable("bilder", "platform");
            e.HasIndex(x => new { x.ObjektTyp, x.ObjektId });
            e.Property(x => x.ObjektTyp).HasMaxLength(30);
            e.Property(x => x.MimeTyp).HasMaxLength(30);
            e.Property(x => x.Unterschrift).HasMaxLength(Bild.MaxUnterschrift);
        });
        b.Entity<Rechtstext>(e =>
        {
            e.ToTable("rechtstexte", "platform");
            e.HasKey(x => x.Art);
            e.Property(x => x.Art).HasMaxLength(30);
            e.Property(x => x.Text).HasMaxLength(Rechtstext.MaxText);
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
            e.Property(x => x.Zahlungsweise).HasConversion<string>().HasMaxLength(20).HasDefaultValue(Zahlweg.Ueberweisung).HasSentinel((Zahlweg)(-1));
            e.Ignore(x => x.AnzeigeName);
            // Unscharfe Namenssuche (pg_trgm), schnell auch bei 20.000 Einträgen.
            e.HasIndex(x => new { x.Nachname, x.Vorname }).HasMethod("gin").HasOperators("gin_trgm_ops", "gin_trgm_ops");
            e.HasOne<Konto>().WithMany().HasForeignKey(x => x.KontoId).OnDelete(DeleteBehavior.SetNull);
            e.HasMany(x => x.Gruppen).WithOne().HasForeignKey(x => x.MitgliedId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Beitragsgruppe>().WithMany().HasForeignKey(x => x.BeitragsgruppeId).OnDelete(DeleteBehavior.SetNull);
        });
        b.Entity<MitgliedEreignis>(e =>
        {
            e.ToTable("ereignisse", "mitglieder");
            e.HasIndex(x => new { x.MitgliedId, x.Datum });
            e.Property(x => x.Text).HasMaxLength(MitgliedEreignis.MaxLaenge);
            e.Property(x => x.Art).HasConversion<string>().HasMaxLength(30);
            e.HasOne<Mitglied>().WithMany().HasForeignKey(x => x.MitgliedId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Konto>().WithMany().HasForeignKey(x => x.ErstelltVon).OnDelete(DeleteBehavior.SetNull);
        });
        b.Entity<Beitragsgruppe>(e =>
        {
            e.ToTable("beitragsgruppen", "mitglieder");
            e.HasIndex(x => x.Name).IsUnique();
            e.Property(x => x.Name).HasMaxLength(Beitragsgruppe.MaxName);
            e.Property(x => x.Aktiv).HasDefaultValue(true);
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
        b.Entity<TerminEinladung>(e =>
        {
            e.ToTable("einladungen", "events");
            e.HasIndex(x => x.TokenHash).IsUnique();
            e.HasIndex(x => new { x.TerminId, x.KontoId }).IsUnique();
            e.Property(x => x.TokenHash).HasMaxLength(64);
            e.HasOne<Termin>().WithMany().HasForeignKey(x => x.TerminId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Konto>().WithMany().HasForeignKey(x => x.KontoId).OnDelete(DeleteBehavior.Cascade);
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
        b.Entity<NachrichtAnhang>(e =>
        {
            e.ToTable("nachricht_anhaenge", "chat");
            e.HasIndex(x => new { x.NachrichtId, x.Nr });
            e.Property(x => x.MimeTyp).HasMaxLength(100);
            e.Property(x => x.Dateiname).HasMaxLength(NachrichtAnhang.MaxDateiname);
            e.Property(x => x.Grund).HasConversion<string>().HasMaxLength(20);
            e.HasOne<Nachricht>().WithMany().HasForeignKey(x => x.NachrichtId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<NachrichtReaktion>(e =>
        {
            e.ToTable("nachricht_reaktionen", "chat");
            e.HasKey(x => new { x.NachrichtId, x.KontoId, x.Symbol });
            e.Property(x => x.Symbol).HasMaxLength(NachrichtReaktion.MaxSymbol);
            e.HasOne<Nachricht>().WithMany().HasForeignKey(x => x.NachrichtId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Konto>().WithMany().HasForeignKey(x => x.KontoId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<Nachricht>(e =>
        {
            e.ToTable("nachrichten", "chat");
            // Paging je Kanal über die sortierbare UUIDv7.
            e.HasIndex(x => new { x.KanalId, x.Id });
            e.Property(x => x.Text).HasMaxLength(Nachricht.MaxLaenge);
            e.Property(x => x.BootName).HasMaxLength(Nachricht.MaxBootName);
            e.Property(x => x.Grund).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => x.Ausgeblendet).HasFilter("ausgeblendet IS NOT NULL");
            e.HasOne<Kanal>().WithMany().HasForeignKey(x => x.KanalId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Konto>().WithMany().HasForeignKey(x => x.KontoId).OnDelete(DeleteBehavior.Restrict);
        });
    }

    private static void FinanzenModell(ModelBuilder b)
    {
        b.Entity<Sollbuchung>(e =>
        {
            e.ToTable("sollbuchungen", "finanzen");
            e.HasIndex(x => new { x.MitgliedId, x.Jahr });
            e.HasIndex(x => new { x.Herkunft, x.HerkunftId, x.Jahr });
            e.Property(x => x.Zweck).HasMaxLength(200);
            e.Property(x => x.Herkunft).HasConversion<string>().HasMaxLength(30);
            e.Property(x => x.Version).IsRowVersion();
            e.Ignore(x => x.Bezahlt);
            e.Ignore(x => x.Status);
            e.HasOne<Mitglied>().WithMany().HasForeignKey(x => x.MitgliedId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.Zahlungen).WithOne().HasForeignKey(x => x.SollbuchungId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(x => x.RechnungId);
            e.HasOne<Rechnung>().WithMany().HasForeignKey(x => x.RechnungId).OnDelete(DeleteBehavior.SetNull);
        });
        b.Entity<Rechnung>(e =>
        {
            e.ToTable("rechnungen", "finanzen");
            e.HasIndex(x => x.Nummer).IsUnique();
            e.HasIndex(x => new { x.Jahr, x.Art, x.Status });
            e.HasIndex(x => x.MitgliedId);
            e.Property(x => x.Nummer).HasMaxLength(20);
            e.Property(x => x.Art).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Versandweg).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.Inhalt).HasColumnType("jsonb");
            e.Property(x => x.Zahlweg).HasConversion<string>().HasMaxLength(20).HasDefaultValue(Zahlweg.Ueberweisung).HasSentinel((Zahlweg)(-1));
            e.Property(x => x.Version).IsRowVersion();
            e.HasOne<Mitglied>().WithMany().HasForeignKey(x => x.MitgliedId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Lastschriftmandat>().WithMany().HasForeignKey(x => x.MandatId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<Lastschriftmandat>(e =>
        {
            e.ToTable("lastschriftmandate", "finanzen");
            e.HasIndex(x => x.Mandatsreferenz).IsUnique();
            e.HasIndex(x => x.MitgliedId);
            // Höchstens ein aktives Mandat je Mitglied.
            e.HasIndex(x => x.MitgliedId, "ix_lastschriftmandate_mitglied_aktiv").IsUnique().HasFilter("status = 'Aktiv'")
                .HasDatabaseName("ix_lastschriftmandate_mitglied_aktiv");
            e.Property(x => x.Mandatsreferenz).HasMaxLength(Lastschriftmandat.MaxMandatsreferenz);
            e.Property(x => x.Kontoinhaber).HasMaxLength(Lastschriftmandat.MaxKontoinhaber);
            e.Property(x => x.IbanGeschuetzt).HasMaxLength(1000);
            e.Property(x => x.IbanMaskiert).HasMaxLength(50);
            e.Property(x => x.Bic).HasMaxLength(11);
            e.Property(x => x.Art).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.WiderrufNotiz).HasMaxLength(Lastschriftmandat.MaxNotiz);
            e.Property(x => x.ScanMimeTyp).HasMaxLength(100);
            e.Property(x => x.ScanDateiname).HasMaxLength(Lastschriftmandat.MaxDateiname);
            e.Property(x => x.Quelle).HasConversion<string>().HasMaxLength(20).HasDefaultValue(MandatQuelle.Papier).HasSentinel((MandatQuelle)(-1));
            e.Property(x => x.OnlineIp).HasMaxLength(64);
            e.Property(x => x.OnlineText).HasMaxLength(Lastschriftmandat.MaxOnlineText);
            e.Property(x => x.Ablehnungsgrund).HasMaxLength(Lastschriftmandat.MaxNotiz);
            e.HasIndex(x => x.Status);
            e.Property(x => x.Version).IsRowVersion();
            e.Ignore(x => x.Verfall);
            e.Ignore(x => x.Verbraucht);
            e.HasOne<Mitglied>().WithMany().HasForeignKey(x => x.MitgliedId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Konto>().WithMany().HasForeignKey(x => x.ErstelltVon).OnDelete(DeleteBehavior.SetNull);
        });
        b.Entity<Mahnung>(e =>
        {
            e.ToTable("mahnungen", "finanzen");
            e.HasIndex(x => new { x.Status, x.MitgliedId });
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Versandweg).HasConversion<string>().HasMaxLength(10);
            e.Property(x => x.Gebuehr).HasPrecision(10, 2);
            e.Property(x => x.Betrag).HasPrecision(10, 2);
            e.Property(x => x.Inhalt).HasColumnType("jsonb");
            e.HasOne<Mitglied>().WithMany().HasForeignKey(x => x.MitgliedId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Sollbuchung>().WithMany().HasForeignKey(x => x.GebuehrSollId).OnDelete(DeleteBehavior.SetNull);
            e.HasMany(x => x.Positionen).WithOne().HasForeignKey(x => x.MahnungId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<MahnEinstellung>(e =>
        {
            e.ToTable("mahn_einstellungen", "finanzen");
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.Gebuehr1).HasPrecision(10, 2);
            e.Property(x => x.Gebuehr2).HasPrecision(10, 2);
            e.Property(x => x.Gebuehr3).HasPrecision(10, 2);
            e.Property(x => x.Text1).HasMaxLength(2000);
            e.Property(x => x.Text2).HasMaxLength(2000);
            e.Property(x => x.Text3).HasMaxLength(2000);
        });
        b.Entity<MahnPosition>(e =>
        {
            e.ToTable("mahnung_positionen", "finanzen");
            e.HasIndex(x => new { x.MahnungId, x.SollbuchungId }).IsUnique();
            e.HasIndex(x => x.SollbuchungId);
            e.HasOne<Sollbuchung>().WithMany().HasForeignKey(x => x.SollbuchungId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<Nummernkreis>(e =>
        {
            e.ToTable("nummernkreise", "finanzen");
            e.HasKey(x => x.Jahr);
            e.Property(x => x.Jahr).ValueGeneratedNever();
        });
        b.Entity<Zahlung>(e =>
        {
            e.ToTable("zahlungen", "finanzen");
            e.Property(x => x.Quelle).HasConversion<string>().HasMaxLength(30);
            e.Property(x => x.Bemerkung).HasMaxLength(500);
            e.HasOne<Konto>().WithMany().HasForeignKey(x => x.ErfasstVon).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => x.EinzugPostenId);
            e.HasOne<EinzugPosten>().WithMany().HasForeignKey(x => x.EinzugPostenId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<BankEinstellung>(e =>
        {
            e.ToTable("bank_einstellungen", "finanzen");
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.Kontoinhaber).HasMaxLength(70);
            e.Property(x => x.Iban).HasMaxLength(34);
            e.Property(x => x.Bic).HasMaxLength(11);
            e.Property(x => x.Bank).HasMaxLength(100);
            e.Property(x => x.GlaeubigerId).HasMaxLength(35);
            e.Property(x => x.RuecklastschriftGebuehr).HasPrecision(10, 2);
        });
        b.Entity<Lastschrifteinzug>(e =>
        {
            e.ToTable("lastschrifteinzuege", "finanzen");
            e.HasIndex(x => x.MsgId).IsUnique();
            e.HasIndex(x => x.Status);
            e.Property(x => x.MsgId).HasMaxLength(35);
            e.Property(x => x.Dateiname).HasMaxLength(100);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.StornoGrund).HasMaxLength(Lastschrifteinzug.MaxGrund);
            e.Property(x => x.Summe).HasPrecision(12, 2);
            e.Property(x => x.GlaeubigerName).HasMaxLength(70);
            e.Property(x => x.GlaeubigerIban).HasMaxLength(34);
            e.Property(x => x.GlaeubigerBic).HasMaxLength(11);
            e.Property(x => x.GlaeubigerId).HasMaxLength(35);
            e.Property(x => x.Version).IsRowVersion();
            e.HasMany(x => x.Posten).WithOne().HasForeignKey(x => x.EinzugId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Konto>().WithMany().HasForeignKey(x => x.ErstelltVon).OnDelete(DeleteBehavior.SetNull);
        });
        b.Entity<EinzugPosten>(e =>
        {
            e.ToTable("einzug_posten", "finanzen");
            e.HasIndex(x => x.RechnungId);
            e.HasIndex(x => x.EndToEndId);
            e.HasIndex(x => new { x.MitgliedId, x.RueckgabeAm });
            e.Property(x => x.Mandatsreferenz).HasMaxLength(Lastschriftmandat.MaxMandatsreferenz);
            e.Property(x => x.Kontoinhaber).HasMaxLength(Lastschriftmandat.MaxKontoinhaber);
            e.Property(x => x.Bic).HasMaxLength(11);
            e.Property(x => x.Betrag).HasPrecision(12, 2);
            e.Property(x => x.Sequenz).HasConversion<string>().HasMaxLength(4);
            e.Property(x => x.EndToEndId).HasMaxLength(35);
            e.Property(x => x.Verwendungszweck).HasMaxLength(140);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.RueckgabeGrund).HasMaxLength(4);
            e.Property(x => x.RueckgabeGebuehr).HasPrecision(10, 2);
            e.HasOne<Rechnung>().WithMany().HasForeignKey(x => x.RechnungId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Mitglied>().WithMany().HasForeignKey(x => x.MitgliedId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Lastschriftmandat>().WithMany().HasForeignKey(x => x.MandatId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Sollbuchung>().WithMany().HasForeignKey(x => x.GebuehrSollId).OnDelete(DeleteBehavior.SetNull);
        });
    }

    private static void ArbeitsdienstModell(ModelBuilder b)
    {
        b.Entity<Arbeitseinsatz>(e =>
        {
            e.ToTable("einsaetze", "arbeitsdienst");
            e.HasIndex(x => new { x.MitgliedId, x.Datum });
            e.HasIndex(x => x.Status);
            e.Property(x => x.Stunden).HasPrecision(5, 2);
            e.Property(x => x.Taetigkeit).HasMaxLength(300);
            e.Property(x => x.Begruendung).HasMaxLength(500);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.HasOne<Mitglied>().WithMany().HasForeignKey(x => x.MitgliedId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Termin>().WithMany().HasForeignKey(x => x.TerminId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<Stundenzettel>().WithMany().HasForeignKey(x => x.StundenzettelId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<Stundenzettel>(e =>
        {
            e.ToTable("stundenzettel", "arbeitsdienst");
            e.HasIndex(x => x.Datum);
            e.Property(x => x.Bezeichnung).HasMaxLength(300);
            e.Property(x => x.Bemerkung).HasMaxLength(1000);
            e.HasOne<Termin>().WithMany().HasForeignKey(x => x.TerminId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<Konto>().WithMany().HasForeignKey(x => x.ErfasstVon).OnDelete(DeleteBehavior.SetNull);
        });
    }

    private static void HafenModell(ModelBuilder b)
    {
        b.Entity<Bereich>(e =>
        {
            e.ToTable("bereiche", "hafen");
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.Anlage).HasConversion<string>().HasMaxLength(20);
        });
        b.Entity<Platz>(e =>
        {
            e.ToTable("plaetze", "hafen");
            e.HasIndex(x => new { x.BereichId, x.Nummer }).IsUnique();
            e.Property(x => x.Nummer).HasMaxLength(20);
            e.Property(x => x.Bemerkung).HasMaxLength(500);
            e.Property(x => x.Platzart).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Version).IsRowVersion();
            e.HasOne(x => x.Bereich).WithMany().HasForeignKey(x => x.BereichId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<Boot>(e =>
        {
            e.ToTable("boote", "hafen");
            e.HasIndex(x => x.EignerId);
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.Typ).HasMaxLength(100);
            e.Property(x => x.Kennzeichen).HasMaxLength(50);
            e.Property(x => x.Liegeort).HasMaxLength(200);
            e.Property(x => x.AisTracking).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Bord).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Art).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Eni).HasMaxLength(8);
            e.Property(x => x.Mmsi).HasMaxLength(9);
            e.Property(x => x.Rufzeichen).HasMaxLength(10);
            e.Property(x => x.Atis).HasMaxLength(10);
            e.Property(x => x.Segelnummer).HasMaxLength(20);
            e.Property(x => x.Werft).HasMaxLength(100);
            e.Property(x => x.FremdEigner).HasMaxLength(100);
            e.Property(x => x.Masthoehe).HasPrecision(5, 2);
            e.Property(x => x.YardstickQuelle).HasMaxLength(Boot.MaxYardstickQuelle);
            e.Property(x => x.Polare).HasMaxLength(Polardiagramm.MaxText);
            e.Property(x => x.Version).IsRowVersion();
            e.HasOne<Mitglied>().WithMany().HasForeignKey(x => x.EignerId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<BootVersicherung>(e =>
        {
            e.ToTable("versicherungen", "hafen");
            e.HasIndex(x => new { x.BootId, x.HochgeladenAm });
            e.Property(x => x.Versicherer).HasMaxLength(100);
            e.Property(x => x.Policennummer).HasMaxLength(50);
            e.Property(x => x.MimeTyp).HasMaxLength(50);
            e.Property(x => x.Dateiname).HasMaxLength(200);
            e.Property(x => x.Bemerkung).HasMaxLength(300);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.HasOne<Boot>().WithMany().HasForeignKey(x => x.BootId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<Mitfahrt>(e =>
        {
            e.ToTable("mitfahrten", "hafen");
            e.HasIndex(x => new { x.BootId, x.Aus });
            e.HasIndex(x => new { x.MitgliedId, x.Aus });
            e.Property(x => x.Gast).HasMaxLength(Mitfahrt.MaxGast);
            e.HasOne<Boot>().WithMany().HasForeignKey(x => x.BootId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Mitglied>().WithMany().HasForeignKey(x => x.MitgliedId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<BootPosition>(e =>
        {
            e.ToTable("positionen", "hafen");
            e.HasIndex(x => new { x.BootId, x.Zeit });
            e.HasIndex(x => new { x.MitfahrtId, x.Zeit });
            e.Property(x => x.Quelle).HasConversion<string>().HasMaxLength(10);
            e.HasOne<Boot>().WithMany().HasForeignKey(x => x.BootId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Mitfahrt>().WithMany().HasForeignKey(x => x.MitfahrtId).OnDelete(DeleteBehavior.SetNull);
        });
        b.Entity<Reservierung>(e =>
        {
            e.ToTable("reservierungen", "hafen");
            e.HasIndex(x => new { x.BootId, x.Bis });
            e.Property(x => x.Bemerkung).HasMaxLength(Reservierung.MaxBemerkung);
            e.HasOne<Boot>().WithMany().HasForeignKey(x => x.BootId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Mitglied>().WithMany().HasForeignKey(x => x.MitgliedId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<Bootsmann>(e =>
        {
            e.ToTable("bootsleute", "hafen");
            e.HasOne<Mitglied>().WithMany().HasForeignKey(x => x.EinweiserId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => x.BootId);
            e.HasIndex(x => x.MitgliedId);
            e.Property(x => x.Rolle).HasConversion<string>().HasMaxLength(20);
            e.HasOne<Boot>().WithMany().HasForeignKey(x => x.BootId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Mitglied>().WithMany().HasForeignKey(x => x.MitgliedId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<Schaden>(e =>
        {
            e.ToTable("schaeden", "hafen");
            e.HasIndex(x => new { x.BootId, x.Status });
            e.Property(x => x.Titel).HasMaxLength(Schaden.MaxTitel);
            e.Property(x => x.Beschreibung).HasMaxLength(Schaden.MaxBeschreibung);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Version).IsRowVersion();
            e.HasOne<Boot>().WithMany().HasForeignKey(x => x.BootId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Konto>().WithMany().HasForeignKey(x => x.GemeldetVon).OnDelete(DeleteBehavior.SetNull);
        });
        b.Entity<BootEreignis>(e =>
        {
            e.ToTable("boot_historie", "hafen");
            e.HasIndex(x => new { x.BootId, x.Zeit });
            e.Property(x => x.Art).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Text).HasMaxLength(BootEreignis.MaxText);
            e.HasOne<Boot>().WithMany().HasForeignKey(x => x.BootId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Konto>().WithMany().HasForeignKey(x => x.KontoId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<Schaden>().WithMany().HasForeignKey(x => x.SchadenId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne<Mitfahrt>().WithMany().HasForeignKey(x => x.MitfahrtId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => x.MitfahrtId);
        });
        b.Entity<BootAnhang>(e =>
        {
            e.ToTable("boot_anhaenge", "hafen");
            e.HasKey(x => x.EreignisId);
            e.Property(x => x.MimeTyp).HasMaxLength(40);
            e.Property(x => x.Dateiname).HasMaxLength(200);
            e.HasOne<BootEreignis>().WithOne().HasForeignKey<BootAnhang>(x => x.EreignisId).OnDelete(DeleteBehavior.Cascade);
        });
        b.Entity<BootDatei>(e =>
        {
            e.ToTable("boot_dateien", "hafen");
            e.HasIndex(x => new { x.BootId, x.Art });
            e.HasIndex(x => x.KontoId);
            e.Property(x => x.Art).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.MimeTyp).HasMaxLength(100);
            e.Property(x => x.Dateiname).HasMaxLength(200);
            e.HasOne<Boot>().WithMany().HasForeignKey(x => x.BootId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Konto>().WithMany().HasForeignKey(x => x.KontoId).OnDelete(DeleteBehavior.SetNull);
        });
        b.Entity<Belegung>(e =>
        {
            e.ToTable("belegungen", "hafen");
            e.HasIndex(x => new { x.PlatzId, x.Von });
            e.HasIndex(x => x.BootId);
            e.Property(x => x.Art).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Bemerkung).HasMaxLength(500);
            e.Property(x => x.Uebergangen).HasMaxLength(500);
            e.HasOne<Platz>().WithMany().HasForeignKey(x => x.PlatzId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Boot>().WithMany().HasForeignKey(x => x.BootId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<Tarifstufe>(e =>
        {
            e.ToTable("tarife", "hafen");
            e.HasIndex(x => new { x.Anlage, x.BisLaenge });
            e.Property(x => x.Anlage).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.BisLaenge).HasPrecision(6, 2);
            e.Property(x => x.Pauschale).HasPrecision(10, 2);
            e.Property(x => x.JeMeter).HasPrecision(10, 2);
        });
        b.Entity<Wartelisteneintrag>(e =>
        {
            e.ToTable("warteliste", "hafen");
            e.HasIndex(x => new { x.Anlage, x.Status, x.Eingang });
            e.Property(x => x.Anlage).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.Bemerkung).HasMaxLength(500);
            e.HasOne<Mitglied>().WithMany().HasForeignKey(x => x.MitgliedId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
