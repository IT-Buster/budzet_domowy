-- Schemat bazy D1 na serwerze. Te same tabele co w aplikacjach, bez kolumny DoWyslania,
-- za to z kolumną Wersja: numerem zmiany z licznika Seq. Aplikacja pyta o wszystko, co ma Wersja > jej kursor.
-- Klucze obce celowo pominięte: wiersze z różnych urządzeń mogą przychodzić w dowolnej kolejności.

CREATE TABLE IF NOT EXISTS Seq (
    Id  INTEGER PRIMARY KEY CHECK (Id = 1),
    V   INTEGER NOT NULL
);
INSERT OR IGNORE INTO Seq (Id, V) VALUES (1, 0);

CREATE TABLE IF NOT EXISTS Dzieci (
    Id          TEXT PRIMARY KEY,
    Imie        TEXT NOT NULL,
    Zmieniono   INTEGER NOT NULL DEFAULT 0,
    Usuniete    INTEGER NOT NULL DEFAULT 0,
    Wersja      INTEGER NOT NULL
);

CREATE TABLE IF NOT EXISTS Zobowiazania (
    Id              TEXT PRIMARY KEY,
    Nazwa           TEXT    NOT NULL,
    Kategoria       TEXT    NOT NULL,
    KwotaGr         INTEGER NOT NULL,
    DzienPlatnosci  INTEGER NOT NULL,
    CoIleMiesiecy   INTEGER NOT NULL,
    DataStartu      TEXT    NOT NULL,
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
    Wersja          INTEGER NOT NULL
);

CREATE TABLE IF NOT EXISTS Platnosci (
    Id              TEXT PRIMARY KEY,
    ZobowiazanieId  TEXT    NOT NULL,
    Rok             INTEGER NOT NULL,
    Miesiac         INTEGER NOT NULL,
    Termin          TEXT    NOT NULL,
    KwotaGr         INTEGER NOT NULL,
    Oplacone        INTEGER NOT NULL DEFAULT 0,
    DataZaplaty     TEXT,
    Uwagi           TEXT,
    Auto            INTEGER NOT NULL DEFAULT 1,
    Zmieniono       INTEGER NOT NULL DEFAULT 0,
    Usuniete        INTEGER NOT NULL DEFAULT 0,
    Wersja          INTEGER NOT NULL
);

-- Od wersji 0.2.0: operacje z wyciągów bankowych (zakupy, przelewy, wpływy).
CREATE TABLE IF NOT EXISTS Operacje (
    Id              TEXT PRIMARY KEY,
    Bank            TEXT    NOT NULL,
    Rachunek        TEXT    NOT NULL,
    DataOperacji    TEXT    NOT NULL,
    DataKsiegowania TEXT,
    Rodzaj          TEXT,
    KwotaGr         INTEGER NOT NULL,
    Kontrahent      TEXT,
    NrKonta         TEXT,
    Tytul           TEXT,
    Kategoria       TEXT,
    PlatnoscId      TEXT,
    Zmieniono       INTEGER NOT NULL DEFAULT 0,
    Usuniete        INTEGER NOT NULL DEFAULT 0,
    Wersja          INTEGER NOT NULL
);

CREATE INDEX IF NOT EXISTS IX_Operacje_Wersja     ON Operacje (Wersja);
CREATE INDEX IF NOT EXISTS IX_Dzieci_Wersja       ON Dzieci (Wersja);
CREATE INDEX IF NOT EXISTS IX_Zobowiazania_Wersja ON Zobowiazania (Wersja);
CREATE INDEX IF NOT EXISTS IX_Platnosci_Wersja    ON Platnosci (Wersja);

-- od 0.7.0: zlecenie „sprawdź pocztę i wyciągi teraz” z aplikacji dla importera na HP 630 (jeden wiersz).
-- Czasy w ms od 1970 UTC. Importer co pół minuty pyta o zlecenie i zapisuje wynik.
CREATE TABLE IF NOT EXISTS Importer (
    Id          INTEGER PRIMARY KEY CHECK (Id = 1),
    Zlecono     INTEGER NOT NULL DEFAULT 0,   -- kiedy aplikacja poprosiła o sprawdzenie
    Zakonczono  INTEGER NOT NULL DEFAULT 0,   -- kiedy importer skończył ostatnie przejście
    Wynik       TEXT,                         -- krótki opis wyniku ostatniego przejścia
    Widziany    INTEGER NOT NULL DEFAULT 0    -- ostatni kontakt importera (czy działa)
);
INSERT OR IGNORE INTO Importer (Id) VALUES (1);
