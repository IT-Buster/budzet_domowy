using Microsoft.Data.Sqlite;

namespace BudzetDomowy.Data;

public static class Database
{
    public static string DbPath { get; private set; } = "";

    private const string Schema = """
        CREATE TABLE IF NOT EXISTS Dzieci (
            Id    INTEGER PRIMARY KEY AUTOINCREMENT,
            Imie  TEXT NOT NULL
        );

        CREATE TABLE IF NOT EXISTS Zobowiazania (
            Id              INTEGER PRIMARY KEY AUTOINCREMENT,
            Nazwa           TEXT    NOT NULL,
            Kategoria       TEXT    NOT NULL,
            KwotaGr         INTEGER NOT NULL,          -- kwota w groszach
            DzienPlatnosci  INTEGER NOT NULL,
            CoIleMiesiecy   INTEGER NOT NULL,          -- 0 = jednorazowo
            DataStartu      TEXT    NOT NULL,          -- yyyy-MM-dd
            DataKonca       TEXT,
            Odbiorca        TEXT,
            NrKonta         TEXT,
            DzieckoId       INTEGER REFERENCES Dzieci(Id) ON DELETE SET NULL,
            Miejsce         TEXT,
            Harmonogram     TEXT,
            Aktywne         INTEGER NOT NULL DEFAULT 1,
            Uwagi           TEXT
        );

        CREATE TABLE IF NOT EXISTS Platnosci (
            Id              INTEGER PRIMARY KEY AUTOINCREMENT,
            ZobowiazanieId  INTEGER NOT NULL REFERENCES Zobowiazania(Id) ON DELETE CASCADE,
            Rok             INTEGER NOT NULL,
            Miesiac         INTEGER NOT NULL,
            Termin          TEXT    NOT NULL,
            KwotaGr         INTEGER NOT NULL,
            Oplacone        INTEGER NOT NULL DEFAULT 0,
            DataZaplaty     TEXT,
            Uwagi           TEXT,
            UNIQUE (ZobowiazanieId, Rok, Miesiac)
        );

        CREATE INDEX IF NOT EXISTS IX_Platnosci_Okres  ON Platnosci (Rok, Miesiac);
        CREATE INDEX IF NOT EXISTS IX_Platnosci_Termin ON Platnosci (Oplacone, Termin);

        CREATE TABLE IF NOT EXISTS Ustawienia (
            Klucz    TEXT PRIMARY KEY,
            Wartosc  TEXT
        );
        """;

    public static void Initialize(string? path = null)
    {
        DbPath = path ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "BudzetDomowy", "budzet.db");
        Directory.CreateDirectory(Path.GetDirectoryName(DbPath)!);

        using var c = Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = Schema;
        cmd.ExecuteNonQuery();
    }

    public static SqliteConnection Open()
    {
        var cs = new SqliteConnectionStringBuilder
        {
            DataSource = DbPath,
            ForeignKeys = true,
            Mode = SqliteOpenMode.ReadWriteCreate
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
}
