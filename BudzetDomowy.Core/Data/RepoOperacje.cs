using System.Globalization;
using BudzetDomowy.Bank;
using Microsoft.Data.Sqlite;

namespace BudzetDomowy.Data;

/// <summary>Operacje z wyciągów bankowych: import, dopasowanie do płatności, lista i podsumowanie wydatków.</summary>
/// <summary>Po czym sortować listę operacji.</summary>
public enum SortOperacji { Data, Kwota, Opis, Kategoria }

public static class RepoOperacje
{
    private const string DF = "yyyy-MM-dd";
    private static string D(DateTime d) => d.ToString(DF, CultureInfo.InvariantCulture);
    private static DateTime PD(string s) => DateTime.ParseExact(s, DF, CultureInfo.InvariantCulture);
    private static string S(SqliteDataReader r, int i) => r.IsDBNull(i) ? "" : r.GetString(i);

    public sealed record WynikImportu(int Dodane, int Pominiete, int Oplacone);

    /// <summary>Które z podanych operacji są już w bazie (wczytane wcześniej, z tego albo innego urządzenia).</summary>
    public static HashSet<string> Istniejace(IEnumerable<string> ids)
    {
        var wynik = new HashSet<string>();
        using var x = Repo.Open();
        foreach (var paczka in ids.Chunk(500))
        {
            var ps = paczka.Select((id, i) => ("$i" + i, (object?)id)).ToArray();
            string lista = string.Join(",", ps.Select(p => p.Item1));
            foreach (var id in x.Query($"SELECT Id FROM Operacje WHERE Id IN ({lista})", r => r.GetString(0), ps))
                wynik.Add(id);
        }
        return wynik;
    }

    /// <summary>Numery własnych rachunków danego banku, z których są już wczytane operacje.</summary>
    public static List<string> RachunkiBanku(string bank)
    {
        using var x = Repo.Open();
        return x.Query("SELECT DISTINCT Rachunek FROM Operacje WHERE Usuniete=0 AND Bank=$b AND Rachunek<>''", r => r.GetString(0), ("$b", bank));
    }

    /// <summary>Własne rachunki danego banku: te z wczytanymi operacjami oraz te, na które były przelewy własne (nawet bez wczytanego wyciągu).</summary>
    public static List<string> RachunkiWlasneBanku(string bank)
    {
        using var x = Repo.Open();
        return x.Query("""
            SELECT Rachunek FROM Operacje WHERE Usuniete=0 AND Bank=$b AND Rachunek<>''
            UNION SELECT NrKonta FROM Operacje WHERE Usuniete=0 AND Bank=$b AND Rodzaj='PRZELEW WŁASNY' AND NrKonta<>''
            """, r => r.GetString(0), ("$b", bank));
    }

    /// <summary>Przygotowuje import: nowe operacje (z kategorią) i propozycje opłacenia płatności.</summary>
    public static (List<Operacja> Nowe, List<Propozycja> Propozycje) Przygotuj(Wyciag w)
    {
        var istniejace = Istniejace(w.Operacje.Select(o => o.Id));
        var kandydaci = w.Operacje.Where(o => !istniejace.Contains(o.Id)).GroupBy(o => o.Id).Select(g => g.First()).ToList();
        if (w.Slaby)
        {
            // powiadomienia uzupełniają tylko okres po ostatnim pełnym wyciągu – wcześniej mamy dokładniejsze dane z CSV
            using var x = Repo.Open();
            var ostatnia = x.Scalar("SELECT MAX(DataOperacji) FROM Operacje WHERE Usuniete=0 AND Rachunek=$r AND Id NOT LIKE 'pw-%'", ("$r", w.Rachunek)) as string;
            if (ostatnia is not null) kandydaci = kandydaci.Where(o => o.DataOperacji.Date > PD(ostatnia)).ToList();
        }
        var nowe = BezDuplikatow(w, kandydaci);
        foreach (var o in nowe) o.Kategoria = Kategoryzacja.Kategoria(o);
        var propozycje = Dopasowanie.Znajdz(nowe, Repo.GetNieoplacone());
        return (nowe, propozycje);
    }

    /// <summary>
    /// Ta sama operacja może przyjść z kilku źródeł (CSV, PDF, powiadomienie e-mail) z nieco innym tekstem, więc jej Id się różni.
    /// Dlatego porównujemy też bank, rachunek, datę i kwotę: ile operacji o takim kluczu jest w pliku, tyle już powinno być w bazie.
    /// Dodajemy tylko nadwyżkę. Operacje z powiadomień (Id „pw-…”) nie blokują pełnych – te je zastąpią przy zapisie.
    /// </summary>
    private static List<Operacja> BezDuplikatow(Wyciag w, List<Operacja> kandydaci)
    {
        if (kandydaci.Count == 0) return kandydaci;
        var wynik = new HashSet<Operacja>();
        using var x = Repo.Open();
        foreach (var g in kandydaci.GroupBy(o => (o.Bank, o.Rachunek, Dzien: o.DataOperacji.Date, o.Kwota)))
        {
            var k = g.Key;
            int wPliku = w.Operacje.Where(o => o.Bank == k.Bank && o.Rachunek == k.Rachunek && o.DataOperacji.Date == k.Dzien && o.Kwota == k.Kwota)
                .Select(o => o.Id).Distinct().Count();
            long wBazie = Convert.ToInt64(x.Scalar(
                "SELECT COUNT(*) FROM Operacje WHERE Usuniete=0 AND Bank=$b AND Rachunek=$r AND DataOperacji=$d AND KwotaGr=$k"
                + (w.Slaby ? "" : " AND Id NOT LIKE 'pw-%'"),
                ("$b", k.Bank), ("$r", k.Rachunek), ("$d", D(k.Dzien)), ("$k", Repo.Gr(k.Kwota))) ?? 0L);
            foreach (var o in g.Take((int)Math.Max(0, wPliku - wBazie))) wynik.Add(o);
        }
        return kandydaci.Where(wynik.Contains).ToList();
    }

    /// <summary>
    /// Zapisuje nowe operacje i opłaca zatwierdzone płatności (data zapłaty i kwota z wyciągu).
    /// Jeśli przy zobowiązaniu nie było numeru konta, a zapłacono przelewem – program go zapamiętuje,
    /// żeby następnym razem dopasowanie było pewne.
    /// </summary>
    public static WynikImportu Importuj(IReadOnlyCollection<Operacja> nowe, IEnumerable<Propozycja> propozycje)
    {
        int oplacone = 0, dodane = 0;
        using (var x = Repo.Open(true))
        {
            long ts = Database.NowMs();
            foreach (var p in propozycje.Where(p => p.Zatwierdzona))
            {
                var o = p.Operacja;
                o.PlatnoscId = p.Platnosc.Id;
                o.Kategoria = p.Platnosc.Kategoria;
                oplacone += x.Exec("""
                    UPDATE Platnosci SET Oplacone=1, DataZaplaty=$d, KwotaGr=$k, Auto=0, Zmieniono=$ts, DoWyslania=1
                    WHERE Id=$id AND Oplacone=0
                    """, ("$d", D(o.DataOperacji)), ("$k", Repo.Gr(-o.Kwota)), ("$ts", ts), ("$id", p.Platnosc.Id));

                if (p.Platnosc.NrKonta.Length == 0 && Kategoryzacja.Przelew(o))
                    x.Exec("""
                        UPDATE Zobowiazania SET NrKonta=$nr, Zmieniono=$ts, DoWyslania=1
                        WHERE Id=$id AND (NrKonta IS NULL OR NrKonta='')
                        """, ("$nr", o.NrKonta), ("$ts", ts), ("$id", p.Platnosc.ZobowiazanieId));
            }

            foreach (var o in nowe)
            {
                if (!o.Id.StartsWith("pw-", StringComparison.Ordinal)) ZastapSlaba(x, o, ts);
                dodane += x.Exec("""
                    INSERT INTO Operacje (Id, Bank, Rachunek, DataOperacji, DataKsiegowania, Rodzaj, KwotaGr, Kontrahent, NrKonta,
                        Tytul, Kategoria, PlatnoscId, Zmieniono, Usuniete, DoWyslania)
                    VALUES ($id, $b, $r, $do, $dk, $ro, $k, $ko, $nr, $t, $kat, $p, $ts, 0, 1)
                    ON CONFLICT(Id) DO NOTHING
                    """,
                    ("$id", o.Id), ("$b", o.Bank), ("$r", o.Rachunek), ("$do", D(o.DataOperacji)),
                    ("$dk", o.DataKsiegowania is DateTime dk ? D(dk) : null), ("$ro", o.Rodzaj), ("$k", Repo.Gr(o.Kwota)),
                    ("$ko", o.Kontrahent), ("$nr", o.NrKonta), ("$t", o.Tytul), ("$kat", o.Kategoria), ("$p", o.PlatnoscId), ("$ts", ts));
            }

            OznaczPrzelewyWlasne(x, ts);
            x.Commit();
        }
        Repo.RaiseChanged();
        return new WynikImportu(dodane, nowe.Count - dodane, oplacone);
    }

    private const string OSelect = """
        SELECT Id, Bank, Rachunek, DataOperacji, DataKsiegowania, Rodzaj, KwotaGr, Kontrahent, NrKonta, Tytul, Kategoria, PlatnoscId
        FROM Operacje WHERE Usuniete = 0
        """;

    private static Operacja ReadO(SqliteDataReader r) => new()
    {
        Id = r.GetString(0),
        Bank = S(r, 1),
        Rachunek = S(r, 2),
        DataOperacji = PD(r.GetString(3)),
        DataKsiegowania = r.IsDBNull(4) ? null : PD(r.GetString(4)),
        Rodzaj = S(r, 5),
        Kwota = r.GetInt64(6) / 100m,
        Kontrahent = S(r, 7),
        NrKonta = S(r, 8),
        Tytul = S(r, 9),
        Kategoria = S(r, 10),
        PlatnoscId = r.IsDBNull(11) ? null : r.GetString(11),
    };

    private static (string Od, string Do) Zakres(int rok, int miesiac)
    {
        var od = new DateTime(rok, miesiac, 1);
        return (D(od), D(od.AddMonths(1).AddDays(-1)));
    }

    /// <summary>Operacje z miesiąca, najnowsze pierwsze. Pusty <paramref name="kategoria"/> = wszystkie.</summary>
    public static List<Operacja> GetOperacje(int rok, int miesiac, string? kategoria = null)
    {
        var (od, @do) = Zakres(rok, miesiac);
        using var x = Repo.Open();
        return string.IsNullOrEmpty(kategoria)
            ? x.Query(OSelect + " AND DataOperacji BETWEEN $od AND $do ORDER BY DataOperacji DESC, Id", ReadO, ("$od", od), ("$do", @do))
            : x.Query(OSelect + " AND DataOperacji BETWEEN $od AND $do AND Kategoria=$k ORDER BY DataOperacji DESC, Id", ReadO,
                ("$od", od), ("$do", @do), ("$k", kategoria));
    }

    /// <summary>Operacje ze wszystkich miesięcy, najnowsze pierwsze (do wyszukiwania).</summary>
    public static List<Operacja> GetWszystkieOperacje(string? kategoria = null)
    {
        using var x = Repo.Open();
        return string.IsNullOrEmpty(kategoria)
            ? x.Query(OSelect + " ORDER BY DataOperacji DESC, Id", ReadO)
            : x.Query(OSelect + " AND Kategoria=$k ORDER BY DataOperacji DESC, Id", ReadO, ("$k", kategoria));
    }

    /// <summary>
    /// Filtr listy operacji: tekst szukany w opisie, kontrahencie, tytule, kategorii i rodzaju (bez wielkości liter),
    /// kwota od–do liczona bez znaku (100–500 obejmuje wydatek -250 i wpływ 300). Potem sortowanie.
    /// </summary>
    public static List<Operacja> Filtruj(IEnumerable<Operacja> ops, string? szukaj, decimal? kwotaOd, decimal? kwotaDo,
        SortOperacji sort = SortOperacji.Data, bool malejaco = true)
    {
        var slowa = (szukaj ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var wynik = ops.Where(o =>
        {
            decimal k = Math.Abs(o.Kwota);
            if (kwotaOd is decimal od && k < od) return false;
            if (kwotaDo is decimal @do && k > @do) return false;
            if (slowa.Length == 0) return true;
            string tekst = $"{o.Opis} {o.Kontrahent} {o.Tytul} {o.Kategoria} {o.Rodzaj} {o.Bank}";
            return slowa.All(w => tekst.Contains(w, StringComparison.CurrentCultureIgnoreCase));
        });
        var cmp = StringComparer.Create(new CultureInfo("pl-PL"), true);
        IOrderedEnumerable<Operacja> posort = sort switch
        {
            SortOperacji.Kwota => malejaco ? wynik.OrderByDescending(o => Math.Abs(o.Kwota)) : wynik.OrderBy(o => Math.Abs(o.Kwota)),
            SortOperacji.Opis => malejaco ? wynik.OrderByDescending(o => o.Opis, cmp) : wynik.OrderBy(o => o.Opis, cmp),
            SortOperacji.Kategoria => malejaco ? wynik.OrderByDescending(o => o.Kategoria, cmp) : wynik.OrderBy(o => o.Kategoria, cmp),
            _ => malejaco ? wynik.OrderByDescending(o => o.DataOperacji) : wynik.OrderBy(o => o.DataOperacji),
        };
        return posort.ThenByDescending(o => o.DataOperacji).ThenBy(o => o.Id).ToList();
    }

    /// <summary>Kwota wpisana przez użytkownika: „1 234,50”, „1234.5”, „250 zł”. Pusty tekst = brak (null).</summary>
    public static bool TryKwota(string? s, out decimal? kwota)
    {
        kwota = null;
        s = (s ?? "").Replace("zł", "").Replace(" ", "").Replace(" ", "").Replace(',', '.').Trim();
        if (s.Length == 0) return true;
        if (!decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal k)) return false;
        kwota = Math.Abs(k);
        return true;
    }

    /// <summary>Suma operacji w kategoriach w danym miesiącu (wydatki ujemne, wpływy dodatnie).</summary>
    public static List<KategoriaSuma> GetSumyKategorii(int rok, int miesiac)
    {
        var (od, @do) = Zakres(rok, miesiac);
        using var x = Repo.Open();
        return x.Query("""
            SELECT Kategoria, SUM(KwotaGr), COUNT(*) FROM Operacje
            WHERE Usuniete = 0 AND DataOperacji BETWEEN $od AND $do
            GROUP BY Kategoria ORDER BY SUM(KwotaGr)
            """, r => new KategoriaSuma(S(r, 0), r.GetInt64(1) / 100m, r.GetInt32(2)), ("$od", od), ("$do", @do));
    }

    /// <summary>Ostatni miesiąc, w którym są operacje (żeby zakładka otwierała się tam, gdzie są dane).</summary>
    public static (int Rok, int Miesiac)? OstatniMiesiac()
    {
        using var x = Repo.Open();
        return x.Scalar("SELECT MAX(DataOperacji) FROM Operacje WHERE Usuniete = 0") is string s
            ? (PD(s).Year, PD(s).Month) : null;
    }

    public static void SetKategoria(string id, string kategoria)
    {
        using (var x = Repo.Open())
            x.Exec("UPDATE Operacje SET Kategoria=$k, Zmieniono=$ts, DoWyslania=1 WHERE Id=$id",
                ("$k", kategoria.Trim()), ("$ts", Database.NowMs()), ("$id", id));
        Repo.RaiseChanged();
    }

    /// <summary>Kategorie użyte w operacjach + domyślne – do listy wyboru.</summary>
    public static List<string> Kategorie()
    {
        using var x = Repo.Open();
        var uzyte = x.Query("SELECT DISTINCT Kategoria FROM Operacje WHERE Usuniete = 0 AND Kategoria <> ''", r => r.GetString(0));
        return Slowniki.KategorieWydatkow.Concat(Slowniki.Kategorie).Concat(uzyte).Distinct().OrderBy(k => k, StringComparer.CurrentCulture).ToList();
    }

    // ------------------------------------------------------------ przelewy między własnymi kontami

    /// <summary>
    /// Pełna operacja (z CSV albo PDF) zastępuje tę samą operację wczytaną wcześniej z powiadomienia e-mail (Id „pw-…”):
    /// ta sama kwota na tym rachunku tego samego lub sąsiedniego dnia. Powiązanie z płatnością i kategoria przechodzą na nową.
    /// </summary>
    private static void ZastapSlaba(Repo.Ctx x, Operacja o, long ts)
    {
        var stara = x.Query("""
            SELECT Id, PlatnoscId, Kategoria FROM Operacje
            WHERE Usuniete=0 AND Id LIKE 'pw-%' AND Bank=$b AND Rachunek=$r AND KwotaGr=$k
              AND ABS(julianday(DataOperacji) - julianday($d)) <= 1
            ORDER BY ABS(julianday(DataOperacji) - julianday($d)), Id LIMIT 1
            """, r => (Id: r.GetString(0), Platnosc: r.IsDBNull(1) ? null : r.GetString(1), Kategoria: S(r, 2)),
            ("$b", o.Bank), ("$r", o.Rachunek), ("$k", Repo.Gr(o.Kwota)), ("$d", D(o.DataOperacji))).FirstOrDefault();
        if (stara.Id is null) return;
        x.Exec("UPDATE Operacje SET Usuniete=1, Zmieniono=$ts, DoWyslania=1 WHERE Id=$id", ("$ts", ts), ("$id", stara.Id));
        if (o.PlatnoscId is null && stara.Platnosc is not null) { o.PlatnoscId = stara.Platnosc; o.Kategoria = stara.Kategoria; }
    }

    /// <summary>
    /// Przelewy między własnymi rachunkami (tymi, z których są zaimportowane wyciągi) to nie wydatek ani wpływ.
    /// Bank nie zawsze nazywa je „własnymi” – np. BLIK na telefon z mBanku do VeloBanku. Dlatego:
    ///   1) operacja z numerem konta drugiej strony równym któremuś z własnych rachunków → „Przelew własny”;
    ///   2) wychodząca operacja bez numeru konta (BLIK) → „Przelew własny”, jeśli na innym własnym rachunku
    ///      tego samego lub kolejnego dnia wpłynęła ta sama kwota z rachunku, z którego wyszła.
    /// Zmienia tylko kategorie nadane automatycznie („Przelewy”, „Wpływy”) i operacje niepowiązane z płatnościami.
    /// </summary>
    internal static int OznaczPrzelewyWlasne(Repo.Ctx x, long ts)
    {
        int n = x.Exec("""
            UPDATE Operacje SET Kategoria=$kat, Zmieniono=$ts, DoWyslania=1
            WHERE Usuniete=0 AND PlatnoscId IS NULL AND Kategoria IN ($przelewy, $wplywy)
              AND NrKonta IS NOT NULL AND NrKonta <> '' AND NrKonta <> Rachunek
              AND NrKonta IN (SELECT DISTINCT Rachunek FROM Operacje WHERE Usuniete=0 AND Rachunek <> '')
            """, ("$kat", Slowniki.KatPrzelewWlasny), ("$ts", ts), ("$przelewy", "Przelewy"), ("$wplywy", Slowniki.KatWplyw));
        n += x.Exec("""
            UPDATE Operacje SET Kategoria=$kat, Zmieniono=$ts, DoWyslania=1
            WHERE Usuniete=0 AND PlatnoscId IS NULL AND Kategoria=$przelewy AND KwotaGr < 0
              AND (NrKonta IS NULL OR NrKonta = '')
              AND EXISTS (SELECT 1 FROM Operacje i
                          WHERE i.Usuniete=0 AND i.Rachunek <> Operacje.Rachunek AND i.NrKonta = Operacje.Rachunek
                            AND i.KwotaGr = -Operacje.KwotaGr
                            AND julianday(i.DataOperacji) - julianday(Operacje.DataOperacji) BETWEEN 0 AND 1)
            """, ("$kat", Slowniki.KatPrzelewWlasny), ("$ts", ts), ("$przelewy", "Przelewy"));
        return n;
    }

    /// <summary>Jednorazowe poprawienie już zaimportowanych operacji (po aktualizacji programu). Zwraca liczbę zmienionych.</summary>
    public static int PoprawPrzelewyWlasne()
    {
        int n;
        using (var x = Repo.Open(true))
        {
            n = OznaczPrzelewyWlasne(x, Database.NowMs());
            x.Commit();
        }
        if (n > 0) Repo.RaiseChanged();
        return n;
    }

    // ------------------------------------------------------------ operacja → rachunek / zajęcia / płatność

    /// <summary>
    /// Nowe zobowiązanie (rachunek albo zajęcia dziecka) wypełnione danymi z operacji: nazwa i odbiorca z kontrahenta,
    /// kwota, numer konta, dzień płatności z daty operacji, start od miesiąca operacji, co miesiąc.
    /// Do poprawienia w formularzu, potem <see cref="PrzypiszDoZobowiazania"/>.
    /// </summary>
    public static Zobowiazanie NoweZobowiazanie(Operacja o, bool zajecia)
    {
        string kto = o.Kontrahent.Split('|')[0].Trim();
        bool przelew = Kategoryzacja.Przelew(o);
        if (!przelew || kto.Contains("VeloBank", StringComparison.OrdinalIgnoreCase)) kto = "";
        // przy płatnościach kartą nazwa sklepu jest w tytule, np. „Spotify P48D0B8051, Stockholm, SE” → „Spotify”
        string nazwa = kto.Length > 0 ? kto : NazwaSklepu(o.Opis);
        if (nazwa.Length > 60) nazwa = nazwa[..60].TrimEnd();
        string kat = zajecia ? Slowniki.KatZajecia
            : o.Kategoria == "Subskrypcje" ? "Abonamenty"
            : Slowniki.Kategorie.Contains(o.Kategoria) ? o.Kategoria
            : KategoriaRachunku(nazwa + " " + o.Tytul);
        return new Zobowiazanie
        {
            Nazwa = nazwa,
            Kategoria = kat,
            Kwota = Math.Abs(o.Kwota),
            DzienPlatnosci = o.DataOperacji.Day,
            CoIleMiesiecy = 1,
            DataStartu = new DateTime(o.DataOperacji.Year, o.DataOperacji.Month, Math.Min(o.DataOperacji.Day, 28)),
            Odbiorca = kto.Length > 0 ? kto : nazwa,
            NrKonta = przelew ? o.NrKonta : "",
            Uwagi = o.Tytul.Length > 0 && o.Tytul != nazwa ? "Tytuł przelewu: " + o.Tytul : "",
        };
    }

    private static readonly (string Kategoria, string[] Slowa)[] RegulyRachunkow =
    {
        ("Prąd", new[] { "fortum", "tauron", "pge ", "enea", "energa", "innogy", "e.on", "eon polska", "prąd", "energi" }),
        ("Gaz", new[] { "pgnig", "gazownia", "polska spółka gazownictwa", " gaz" }),
        ("Ogrzewanie", new[] { "opec", "veolia", "ciepł", "pec ", "mpec" }),
        ("Woda i ścieki", new[] { "wodociąg", "mpwik", "pwik", "wod-kan", "woda" }),
        ("Internet / TV / telefon", new[] { "vectra", "orange", "play ", "p4 sp", "plus ", "polkomtel", "t-mobile", "upc", "netia", "inea", "canal+", "polsat" }),
        ("Wywóz śmieci", new[] { "odpady", "śmieci", "smieci" }),
        ("Ubezpieczenie", new[] { "pzu", "warta", "ergo hestia", "allianz", "generali", "ubezpiecz" }),
        ("Czynsz / administracja", new[] { "wspólnota", "spółdzielnia", "czynsz", "administrac" }),
        ("Kredyt / pożyczka", new[] { "rata", "kredyt", "pożyczk" }),
    };

    private static string KategoriaRachunku(string tekst)
    {
        string t = " " + tekst.ToLowerInvariant() + " ";
        return RegulyRachunkow.FirstOrDefault(r => r.Slowa.Any(t.Contains)).Kategoria ?? "Inne";
    }

    private static string NazwaSklepu(string opis)
    {
        string pierwsza = opis.Split(',')[0];
        var slowa = pierwsza.Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => !w.Any(char.IsDigit) && w != "*").ToList();
        string n = string.Join(' ', slowa).Trim(' ', '*', '-', '.');
        return n.Length >= 2 ? n : opis.Trim();
    }

    /// <summary>
    /// Oznacza jako opłaconą płatność zobowiązania z miesiąca operacji (tworzy ją, jeśli jej nie ma – np. dla miesięcy
    /// sprzed założenia zobowiązania) i wiąże z nią operację.
    /// </summary>
    public static void PrzypiszDoZobowiazania(Operacja o, Zobowiazanie z)
    {
        int rok = o.DataOperacji.Year, mies = o.DataOperacji.Month;
        // jednorazowe: płatność jest w miesiącu terminu
        if (z.CoIleMiesiecy == 0) { rok = z.DataStartu.Year; mies = z.DataStartu.Month; }
        DateTime termin = z.TerminW(rok, mies) ?? o.DataOperacji.Date;
        string pid = Platnosc.MakeId(z.Id, rok, mies);

        using (var x = Repo.Open(true))
        {
            long ts = Database.NowMs();
            x.Exec("""
                INSERT INTO Platnosci (Id, ZobowiazanieId, Rok, Miesiac, Termin, KwotaGr, Oplacone, DataZaplaty, Auto, Zmieniono, Usuniete, DoWyslania)
                VALUES ($id, $z, $r, $m, $t, $k, 1, $dz, 0, $ts, 0, 1)
                ON CONFLICT(Id) DO NOTHING
                """, ("$id", pid), ("$z", z.Id), ("$r", rok), ("$m", mies), ("$t", D(termin)),
                ("$k", Repo.Gr(Math.Abs(o.Kwota))), ("$dz", D(o.DataOperacji)), ("$ts", ts));
            Powiaz(x, o, pid, z.Id, z.Kategoria, z.NrKonta, ts);
            x.Commit();
        }
        Repo.RaiseChanged();
    }

    /// <summary>Wiąże operację z istniejącą płatnością z listy: płatność dostaje datę i kwotę z wyciągu.</summary>
    public static void PrzypiszDoPlatnosci(Operacja o, Platnosc p)
    {
        using (var x = Repo.Open(true))
        {
            Powiaz(x, o, p.Id, p.ZobowiazanieId, p.Kategoria, p.NrKonta, Database.NowMs());
            x.Commit();
        }
        Repo.RaiseChanged();
    }

    private static void Powiaz(Repo.Ctx x, Operacja o, string platnoscId, string zobowiazanieId, string kategoria, string nrKonta, long ts)
    {
        if (o.PlatnoscId is string stara && stara != platnoscId) OdlaczPlatnosc(x, stara, ts);

        x.Exec("""
            UPDATE Platnosci SET Oplacone=1, DataZaplaty=$d, KwotaGr=$k, Usuniete=0, Auto=0, Zmieniono=$ts, DoWyslania=1
            WHERE Id=$id
            """, ("$d", D(o.DataOperacji)), ("$k", Repo.Gr(Math.Abs(o.Kwota))), ("$ts", ts), ("$id", platnoscId));
        x.Exec("UPDATE Operacje SET PlatnoscId=$p, Kategoria=$kat, Zmieniono=$ts, DoWyslania=1 WHERE Id=$id",
            ("$p", platnoscId), ("$kat", kategoria), ("$ts", ts), ("$id", o.Id));
        // numer konta odbiorcy z przelewu – następnym razem import dopasuje pewnie
        if (nrKonta.Length == 0 && Kategoryzacja.Przelew(o) && o.NrKonta.Length > 0)
            x.Exec("""
                UPDATE Zobowiazania SET NrKonta=$nr, Zmieniono=$ts, DoWyslania=1
                WHERE Id=$id AND (NrKonta IS NULL OR NrKonta='')
                """, ("$nr", o.NrKonta), ("$ts", ts), ("$id", zobowiazanieId));
        o.PlatnoscId = platnoscId;
        o.Kategoria = kategoria;
    }

    /// <summary>Odłącza operację od płatności; płatność wraca do nieopłaconych, operacja do kategorii z reguł.</summary>
    public static void Odlacz(Operacja o)
    {
        if (o.PlatnoscId is not string pid) return;
        using (var x = Repo.Open(true))
        {
            long ts = Database.NowMs();
            OdlaczPlatnosc(x, pid, ts);
            o.PlatnoscId = null;
            o.Kategoria = Kategoryzacja.Kategoria(o);
            x.Exec("UPDATE Operacje SET PlatnoscId=NULL, Kategoria=$kat, Zmieniono=$ts, DoWyslania=1 WHERE Id=$id",
                ("$kat", o.Kategoria), ("$ts", ts), ("$id", o.Id));
            x.Commit();
        }
        Repo.RaiseChanged();
    }

    private static void OdlaczPlatnosc(Repo.Ctx x, string platnoscId, long ts) =>
        x.Exec("UPDATE Platnosci SET Oplacone=0, DataZaplaty=NULL, Auto=0, Zmieniono=$ts, DoWyslania=1 WHERE Id=$id",
            ("$ts", ts), ("$id", platnoscId));

    /// <summary>
    /// Nieopłacone płatności, które ta operacja mogłaby opłacić: termin do 60 dni od operacji,
    /// najpierw najbardziej podobne (kwota, nazwa, data).
    /// </summary>
    public static List<Platnosc> PlatnosciDoPrzypisania(Operacja o)
    {
        decimal kwota = Math.Abs(o.Kwota);
        string tekst = (o.Kontrahent + " " + o.Tytul).ToLowerInvariant();
        return Repo.GetNieoplacone()
            .Where(p => Math.Abs((p.Termin - o.DataOperacji).TotalDays) <= 60)
            .OrderByDescending(p =>
                (p.Kwota == kwota ? 30 : p.Kwota > 0 && Math.Abs(p.Kwota - kwota) <= p.Kwota * 0.2m ? 15 : 0)
                + (p.NrKonta.Length > 0 && p.NrKonta == o.NrKonta ? 50 : 0)
                + (tekst.Contains(p.Nazwa.ToLowerInvariant()) || (p.Odbiorca.Length > 2 && tekst.Contains(p.Odbiorca.ToLowerInvariant())) ? 20 : 0)
                - Math.Abs((p.Termin - o.DataOperacji).TotalDays) / 2)
            .ToList();
    }

    /// <summary>
    /// Szuka w już wczytanych wyciągach przelewów, które opłacają nieopłacone płatności (np. po dodaniu nowego rachunku
    /// albo gdy wyciąg przyszedł przed utworzeniem płatności). Bierze wydatki z ostatnich <paramref name="dni"/> dni,
    /// jeszcze niepowiązane z żadną płatnością.
    /// </summary>
    public static List<Propozycja> ZnajdzZaplacone(int dni = 120)
    {
        var od = DateTime.Today.AddDays(-dni);
        var ops = GetWszystkieOperacje().Where(o => o.PlatnoscId is null && o.Kwota < 0 && o.DataOperacji >= od).ToList();
        var prop = Dopasowanie.Znajdz(ops, Repo.GetNieoplacone());
        foreach (var p in prop) p.Zatwierdzona = p.Pewna;
        return prop;
    }

    /// <summary>Zapisuje zatwierdzone propozycje z <see cref="ZnajdzZaplacone"/>. Zwraca liczbę opłaconych.</summary>
    public static int ZapiszZaplacone(IEnumerable<Propozycja> propozycje)
    {
        int n = 0;
        foreach (var p in propozycje.Where(p => p.Zatwierdzona)) { PrzypiszDoPlatnosci(p.Operacja, p.Platnosc); n++; }
        return n;
    }

    /// <summary>Płatność, którą opłaca operacja (do opisu), albo null.</summary>
    public static Platnosc? OplacanaPlatnosc(string? platnoscId)
    {
        if (platnoscId is null) return null;
        using var x = Repo.Open();
        return x.Query(Repo.PSelectSql + " AND p.Id=$id", Repo.ReadPlatnosc, ("$id", platnoscId)).FirstOrDefault();
    }
}
