using Microsoft.Data.Sqlite;

namespace BudzetDomowy.Data;

/// <summary>
/// Lokalna baza SQLite (na komputerze i na telefonie). Każde urządzenie ma własną kopię danych,
/// a <see cref="Sync.SyncService"/> wymienia zmiany z serwerem w Cloudflare.
///
/// Kolumny synchronizacji w każdej tabeli:
///   Zmieniono  – czas zmiany w ms od 1970 UTC (przy konflikcie wygrywa późniejsza zmiana),
///   Usuniete   – 1 = usunięte (wpis zostaje, żeby usunięcie dotarło na inne urządzenia),
///   DoWyslania – 1 = zmiana lokalna jeszcze niewysłana na serwer.
/// </summary>
public static class Database
{
    public static string DbPath { get; private set; } = "";

    /// <summary>
    /// Wersja schematu (PRAGMA user_version). 0 = baza z wersji 0.0.1 (identyfikatory liczbowe),
    /// 2 = wersja 0.1.x, 3 = od 0.2.0 tabela Operacje (wyciągi bankowe; dochodzi przez CREATE TABLE IF NOT EXISTS).
    /// </summary>
    private const int SchemaVersion = 3;

    private const string Schema = """
        CREATE TABLE IF NOT EXISTS Dzieci (
            Id          TEXT PRIMARY KEY,
            Imie        TEXT NOT NULL,
            Zmieniono   INTEGER NOT NULL DEFAULT 0,
            Usuniete    INTEGER NOT NULL DEFAULT 0,
            DoWyslania  INTEGER NOT NULL DEFAULT 1
        );

        CREATE TABLE IF NOT EXISTS Zobowiazania (
            Id              TEXT PRIMARY KEY,
            Nazwa           TEXT    NOT NULL,
            Kategoria       TEXT    NOT NULL,
            KwotaGr         INTEGER NOT NULL,          -- kwota w groszach
            DzienPlatnosci  INTEGER NOT NULL,
            CoIleMiesiecy   INTEGER NOT NULL,          -- 0 = jednorazowo
            DataStartu      TEXT    NOT NULL,          -- yyyy-MM-dd
            DataKonca       TEXT,
            Odbiorca        TEXT,
            NrKonta         TEXT,
            DzieckoId       TEXT,
            Miejsce         TEXT,
            Harmonogram     TEXT,
            Aktywne         INTEGER NOT NULL DEFAULT 1,
            Uwagi           TEXT,
            Zmieniono       INTEGER NOT NULL DEFAULT 0,
            Usuniete        INTEGER NOT NULL DEFAULT 0,
            DoWyslania      INTEGER NOT NULL DEFAULT 1
        );

        CREATE TABLE IF NOT EXISTS Platnosci (
            Id              TEXT PRIMARY KEY,          -- {ZobowiazanieId}:{rrrr-mm}
            ZobowiazanieId  TEXT    NOT NULL,
            Rok             INTEGER NOT NULL,
            Miesiac         INTEGER NOT NULL,
            Termin          TEXT    NOT NULL,
            KwotaGr         INTEGER NOT NULL,
            Oplacone        INTEGER NOT NULL DEFAULT 0,
            DataZaplaty     TEXT,
            Uwagi           TEXT,
            Auto            INTEGER NOT NULL DEFAULT 1, -- 1 = utworzona automatycznie, 0 = zmieniona przez użytkownika
            Zmieniono       INTEGER NOT NULL DEFAULT 0,
            Usuniete        INTEGER NOT NULL DEFAULT 0,
            DoWyslania      INTEGER NOT NULL DEFAULT 1
        );

        CREATE INDEX IF NOT EXISTS IX_Platnosci_Zob    ON Platnosci (ZobowiazanieId);
        CREATE INDEX IF NOT EXISTS IX_Platnosci_Okres  ON Platnosci (Rok, Miesiac);
        CREATE INDEX IF NOT EXISTS IX_Platnosci_Termin ON Platnosci (Oplacone, Termin);

        CREATE TABLE IF NOT EXISTS Operacje (
            Id              TEXT PRIMARY KEY,          -- skrót treści operacji, ten sam przy ponownym imporcie
            Bank            TEXT    NOT NULL,
            Rachunek        TEXT    NOT NULL,          -- własny rachunek, z którego jest wyciąg
            DataOperacji    TEXT    NOT NULL,
            DataKsiegowania TEXT,
            Rodzaj          TEXT,
            KwotaGr         INTEGER NOT NULL,          -- ujemna = wydatek
            Kontrahent      TEXT,
            NrKonta         TEXT,
            Tytul           TEXT,
            Kategoria       TEXT,
            PlatnoscId      TEXT,                      -- płatność opłacona tą operacją
            Zmieniono       INTEGER NOT NULL DEFAULT 0,
            Usuniete        INTEGER NOT NULL DEFAULT 0,
            DoWyslania      INTEGER NOT NULL DEFAULT 1
        );

        CREATE INDEX IF NOT EXISTS IX_Operacje_Data ON Operacje (DataOperacji);

        CREATE TABLE IF NOT EXISTS Ustawienia (
            Klucz    TEXT PRIMARY KEY,
            Wartosc  TEXT
        );
        """;

    /// <summary>
    /// Przenosi dane z bazy wersji 0.0.1: liczbowe identyfikatory zamienia na GUID-y
    /// i oznacza wszystko do wysłania na serwer.
    /// </summary>
    private const string MigrationFromV1 = """
        ALTER TABLE Dzieci       RENAME TO Dzieci_v1;
        ALTER TABLE Zobowiazania RENAME TO Zobowiazania_v1;
        ALTER TABLE Platnosci    RENAME TO Platnosci_v1;
        DROP INDEX IF EXISTS IX_Platnosci_Okres;
        DROP INDEX IF EXISTS IX_Platnosci_Termin;

        ALTER TABLE Dzieci_v1       ADD COLUMN NoweId TEXT;
        ALTER TABLE Zobowiazania_v1 ADD COLUMN NoweId TEXT;
        UPDATE Dzieci_v1       SET NoweId = lower(hex(randomblob(16)));
        UPDATE Zobowiazania_v1 SET NoweId = lower(hex(randomblob(16)));
        """;

    private const string MigrationCopy = """
        INSERT INTO Dzieci (Id, Imie, Zmieniono)
        SELECT NoweId, Imie, $ts FROM Dzieci_v1;

        INSERT INTO Zobowiazania (Id, Nazwa, Kategoria, KwotaGr, DzienPlatnosci, CoIleMiesiecy, DataStartu, DataKonca,
            Odbiorca, NrKonta, DzieckoId, Miejsce, Harmonogram, Aktywne, Uwagi, Zmieniono)
        SELECT z.NoweId, z.Nazwa, z.Kategoria, z.KwotaGr, z.DzienPlatnosci, z.CoIleMiesiecy, z.DataStartu, z.DataKonca,
            z.Odbiorca, z.NrKonta, d.NoweId, z.Miejsce, z.Harmonogram, z.Aktywne, z.Uwagi, $ts
        FROM Zobowiazania_v1 z LEFT JOIN Dzieci_v1 d ON d.Id = z.DzieckoId;

        INSERT INTO Platnosci (Id, ZobowiazanieId, Rok, Miesiac, Termin, KwotaGr, Oplacone, DataZaplaty, Uwagi, Auto, Zmieniono)
        SELECT z.NoweId || ':' || printf('%04d-%02d', p.Rok, p.Miesiac), z.NoweId, p.Rok, p.Miesiac, p.Termin, p.KwotaGr,
            p.Oplacone, p.DataZaplaty, p.Uwagi, 0, $ts
        FROM Platnosci_v1 p JOIN Zobowiazania_v1 z ON z.Id = p.ZobowiazanieId;

        DROP TABLE Platnosci_v1;
        DROP TABLE Zobowiazania_v1;
        DROP TABLE Dzieci_v1;
        """;

    /// <summary>Domyślna ścieżka na Windows: Dokumenty\BudzetDomowy\budzet.db. Android podaje własną.</summary>
    public static void Initialize(string? path = null)
    {
        DbPath = path ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "BudzetDomowy", "budzet.db");
        Directory.CreateDirectory(Path.GetDirectoryName(DbPath)!);

        using var c = Open();
        Exec(c, null, "PRAGMA journal_mode=WAL;");
        long version = Convert.ToInt64(Scalar(c, "PRAGMA user_version"));
        if (version >= SchemaVersion) return;

        bool oldTables = Convert.ToInt64(Scalar(c, "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='Dzieci'")) > 0;
        if (version == 0 && oldTables)
        {
            // kopia na wszelki wypadek, zanim cokolwiek zmienimy
            string bak = DbPath + ".przed-migracja-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".bak";
            using (var dst = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = bak, Pooling = false }.ToString()))
            {
                dst.Open();
                c.BackupDatabase(dst);
            }

            using var tx = c.BeginTransaction();
            Exec(c, tx, MigrationFromV1);
            Exec(c, tx, Schema);
            Exec(c, tx, MigrationCopy, ("$ts", NowMs()));
            Exec(c, tx, $"PRAGMA user_version = {SchemaVersion}");
            tx.Commit();
        }
        else
        {
            using var tx = c.BeginTransaction();
            Exec(c, tx, Schema);
            Exec(c, tx, $"PRAGMA user_version = {SchemaVersion}");
            tx.Commit();
        }
    }

    public static long NowMs() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    public static string NewId() => Guid.NewGuid().ToString("N");

    public static SqliteConnection Open()
    {
        var cs = new SqliteConnectionStringBuilder
        {
            DataSource = DbPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            DefaultTimeout = 30
        }.ToString();
        var c = new SqliteConnection(cs);
        c.Open();
        return c;
    }

    public static void Backup(string targetPath)
    {
        using var src = Open();
        using var dst = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = targetPath, Pooling = false }.ToString());
        dst.Open();
        src.BackupDatabase(dst);
    }

    private static void Exec(SqliteConnection c, SqliteTransaction? tx, string sql, params (string, object?)[] ps)
    {
        using var cmd = c.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        foreach (var (n, v) in ps) cmd.Parameters.AddWithValue(n, v ?? DBNull.Value);
        cmd.ExecuteNonQuery();
    }

    private static object? Scalar(SqliteConnection c, string sql)
    {
        using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        return cmd.ExecuteScalar();
    }
}
