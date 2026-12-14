using System.Globalization;
using Microsoft.Data.Sqlite;

namespace BudzetDomowy.Data;

/// <summary>
/// Wszystkie operacje na lokalnej bazie danych. Każda zmiana zapisuje czas modyfikacji
/// i oznacza wiersz do wysłania na serwer; usuwanie tylko oznacza wiersz jako usunięty.
/// </summary>
public static class Repo
{
    private const string DF = "yyyy-MM-dd";
    private const string KluczOstatniMiesiac = "OstatniWygenerowanyMiesiac";

    /// <summary>Wywoływane po każdej lokalnej zmianie danych (np. żeby zaplanować synchronizację).</summary>
    public static event Action? Changed;

    private static void Notify() => Changed?.Invoke();

    internal static void RaiseChanged() => Notify();

    // ------------------------------------------------------------ pomocnicze

    internal sealed class Ctx : IDisposable
    {
        public readonly SqliteConnection C;
        public readonly SqliteTransaction? T;

        public Ctx(bool transaction)
        {
            C = Database.Open();
            if (transaction) T = C.BeginTransaction();
        }

        public SqliteCommand Cmd(string sql, params (string Name, object? Value)[] ps)
        {
            var cmd = C.CreateCommand();
            cmd.CommandText = sql;
            cmd.Transaction = T;
            foreach (var (n, v) in ps) cmd.Parameters.AddWithValue(n, v ?? DBNull.Value);
            return cmd;
        }

        public int Exec(string sql, params (string, object?)[] ps)
        {
            using var cmd = Cmd(sql, ps);
            return cmd.ExecuteNonQuery();
        }

        public object? Scalar(string sql, params (string, object?)[] ps)
        {
            using var cmd = Cmd(sql, ps);
            var r = cmd.ExecuteScalar();
            return r is DBNull ? null : r;
        }

        public List<T2> Query<T2>(string sql, Func<SqliteDataReader, T2> map, params (string, object?)[] ps)
        {
            using var cmd = Cmd(sql, ps);
            using var r = cmd.ExecuteReader();
            var list = new List<T2>();
            while (r.Read()) list.Add(map(r));
            return list;
        }

        public void Commit() => T?.Commit();

        public void Dispose()
        {
            T?.Dispose();
            C.Dispose();
        }
    }

    internal static Ctx Open(bool tx = false) => new(tx);

    private static string D(DateTime d) => d.ToString(DF, CultureInfo.InvariantCulture);
    private static DateTime PD(string s) => DateTime.ParseExact(s, DF, CultureInfo.InvariantCulture);
    private static string? DN(DateTime? d) => d is DateTime x ? D(x) : null;
    internal static long Gr(decimal kwota) => (long)Math.Round(kwota * 100m, MidpointRounding.AwayFromZero);
    private static decimal Zl(long gr) => gr / 100m;
    private static string S(SqliteDataReader r, int i) => r.IsDBNull(i) ? "" : r.GetString(i);
    private static string? NullIfEmpty(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    public static int Ym(int rok, int miesiac) => rok * 12 + miesiac - 1;
    public static (int Rok, int Miesiac) FromYm(int ym) => (ym / 12, ym % 12 + 1);
    public static int CurrentYm => Ym(DateTime.Today.Year, DateTime.Today.Month);

    // ------------------------------------------------------------ ustawienia

    public static string? GetSetting(string key)
    {
        using var x = Open();
        return x.Scalar("SELECT Wartosc FROM Ustawienia WHERE Klucz=$k", ("$k", key)) as string;
    }

    public static void SetSetting(string key, string? value)
    {
        using var x = Open();
        SetSetting(x, key, value);
    }

    internal static void SetSetting(Ctx x, string key, string? value) =>
        x.Exec("INSERT INTO Ustawienia (Klucz, Wartosc) VALUES ($k, $v) ON CONFLICT(Klucz) DO UPDATE SET Wartosc=$v",
            ("$k", key), ("$v", value));

    // ------------------------------------------------------------ dzieci

    public static List<Dziecko> GetDzieci()
    {
        using var x = Open();
        return x.Query("SELECT Id, Imie FROM Dzieci WHERE Usuniete=0 ORDER BY Imie",
            r => new Dziecko { Id = r.GetString(0), Imie = r.GetString(1) });
    }

    public static string AddDziecko(string imie)
    {
        string id = Database.NewId();
        using (var x = Open())
            x.Exec("INSERT INTO Dzieci (Id, Imie, Zmieniono, DoWyslania) VALUES ($id, $i, $ts, 1)",
                ("$id", id), ("$i", imie.Trim()), ("$ts", Database.NowMs()));
        Notify();
        return id;
    }

    public static void RenameDziecko(string id, string imie)
    {
        using (var x = Open())
            x.Exec("UPDATE Dzieci SET Imie=$i, Zmieniono=$ts, DoWyslania=1 WHERE Id=$id",
                ("$i", imie.Trim()), ("$ts", Database.NowMs()), ("$id", id));
        Notify();
    }

    /// <summary>Usuwa dziecko; jego zajęcia zostają, ale bez przypisanego dziecka.</summary>
    public static void DeleteDziecko(string id)
    {
        using (var x = Open(true))
        {
            long ts = Database.NowMs();
            x.Exec("UPDATE Dzieci SET Usuniete=1, Zmieniono=$ts, DoWyslania=1 WHERE Id=$id", ("$ts", ts), ("$id", id));
            x.Exec("UPDATE Zobowiazania SET DzieckoId=NULL, Zmieniono=$ts, DoWyslania=1 WHERE DzieckoId=$id", ("$ts", ts), ("$id", id));
            x.Commit();
        }
        Notify();
    }

    // ------------------------------------------------------------ zobowiązania

    private const string ZSelect = """
        SELECT z.Id, z.Nazwa, z.Kategoria, z.KwotaGr, z.DzienPlatnosci, z.CoIleMiesiecy,
               z.DataStartu, z.DataKonca, z.Odbiorca, z.NrKonta, z.DzieckoId, z.Miejsce,
               z.Harmonogram, z.Aktywne, z.Uwagi, d.Imie, z.Zmieniono
        FROM Zobowiazania z
        LEFT JOIN Dzieci d ON d.Id = z.DzieckoId AND d.Usuniete = 0
        WHERE z.Usuniete = 0
        """;

    private static Zobowiazanie ReadZ(SqliteDataReader r) => new()
    {
        Id = r.GetString(0),
        Nazwa = r.GetString(1),
        Kategoria = r.GetString(2),
        Kwota = Zl(r.GetInt64(3)),
        DzienPlatnosci = r.GetInt32(4),
        CoIleMiesiecy = r.GetInt32(5),
        DataStartu = PD(r.GetString(6)),
        DataKonca = r.IsDBNull(7) ? null : PD(r.GetString(7)),
        Odbiorca = S(r, 8),
        NrKonta = S(r, 9),
        DzieckoId = r.IsDBNull(10) ? null : r.GetString(10),
        Miejsce = S(r, 11),
        Harmonogram = S(r, 12),
        Aktywne = r.GetInt64(13) != 0,
        Uwagi = S(r, 14),
        DzieckoImie = S(r, 15),
        Zmieniono = r.GetInt64(16)
    };

    /// <summary>Lokalizacje do wyboru: domyślne + użyte w rachunkach (bez zajęć dzieci).</summary>
    public static List<string> GetLokalizacje()
    {
        using var x = Open();
        var uzyte = x.Query("SELECT DISTINCT Miejsce FROM Zobowiazania WHERE Usuniete=0 AND Kategoria<>$z AND Miejsce IS NOT NULL AND Miejsce<>''",
            r => r.GetString(0), ("$z", Slowniki.KatZajecia));
        return Slowniki.Lokalizacje.Concat(uzyte).Distinct().ToList();
    }

    public static List<Zobowiazanie> GetZobowiazania()
    {
        using var x = Open();
        return x.Query(ZSelect + " ORDER BY z.Aktywne DESC, z.Kategoria, z.Nazwa", ReadZ);
    }

    /// <summary>Zapisuje zobowiązanie i przelicza jego nieopłacone płatności od bieżącego miesiąca.</summary>
    public static string SaveZobowiazanie(Zobowiazanie z)
    {
        using (var x = Open(true))
        {
            bool nowe = string.IsNullOrEmpty(z.Id);
            if (nowe) z.Id = Database.NewId();
            z.Zmieniono = Database.NowMs();

            var ps = new (string, object?)[]
            {
                ("$n", z.Nazwa.Trim()), ("$k", z.Kategoria.Trim()), ("$kw", Gr(z.Kwota)),
                ("$dz", z.DzienPlatnosci), ("$c", z.CoIleMiesiecy), ("$ds", D(z.DataStartu)),
                ("$dk", DN(z.DataKonca)), ("$o", NullIfEmpty(z.Odbiorca)), ("$nr", NullIfEmpty(z.NrKonta)),
                ("$dzi", NullIfEmpty(z.DzieckoId)), ("$m", NullIfEmpty(z.Miejsce)), ("$h", NullIfEmpty(z.Harmonogram)),
                ("$a", z.Aktywne ? 1 : 0), ("$u", NullIfEmpty(z.Uwagi)), ("$id", z.Id), ("$ts", z.Zmieniono)
            };

            x.Exec("""
                INSERT INTO Zobowiazania (Id, Nazwa, Kategoria, KwotaGr, DzienPlatnosci, CoIleMiesiecy, DataStartu,
                    DataKonca, Odbiorca, NrKonta, DzieckoId, Miejsce, Harmonogram, Aktywne, Uwagi, Zmieniono, Usuniete, DoWyslania)
                VALUES ($id, $n, $k, $kw, $dz, $c, $ds, $dk, $o, $nr, $dzi, $m, $h, $a, $u, $ts, 0, 1)
                ON CONFLICT(Id) DO UPDATE SET Nazwa=$n, Kategoria=$k, KwotaGr=$kw, DzienPlatnosci=$dz, CoIleMiesiecy=$c,
                    DataStartu=$ds, DataKonca=$dk, Odbiorca=$o, NrKonta=$nr, DzieckoId=$dzi, Miejsce=$m,
                    Harmonogram=$h, Aktywne=$a, Uwagi=$u, Zmieniono=$ts, Usuniete=0, DoWyslania=1
                """, ps);

            Regenerate(x, z);
            x.Commit();
        }
        Notify();
        return z.Id;
    }

    /// <summary>
    /// Usuwa nieopłacone płatności zobowiązania od bieżącego miesiąca i tworzy je na nowo wg aktualnych ustawień.
    /// Opłacone pozycje (historia) oraz płatności zmienione ręcznie (kwota z faktury, inny termin, usunięte z miesiąca)
    /// pozostają nietknięte – przelicza tylko te, które program utworzył sam (Auto=1).
    /// </summary>
    private static void Regenerate(Ctx x, Zobowiazanie z)
    {
        int cur = CurrentYm;
        int from = cur;
        // jednorazową płatność z niedawnej przeszłości też warto zarejestrować jako zaległą
        int startYm = Ym(z.DataStartu.Year, z.DataStartu.Month);
        if (z.CoIleMiesiecy == 0 && startYm < cur && startYm >= cur - 12) from = startYm;

        x.Exec("""
            UPDATE Platnosci SET Usuniete=1, Auto=1, Zmieniono=$ts, DoWyslania=1
            WHERE ZobowiazanieId=$id AND Oplacone=0 AND Auto=1 AND Usuniete=0 AND (Rok*12+Miesiac-1) >= $f
            """, ("$id", z.Id), ("$f", from), ("$ts", z.Zmieniono));

        int last = Math.Max(GetLastYm(x) ?? cur, cur);
        for (int ym = from; ym <= last; ym++) GenMonth(x, z, ym, revive: true);
    }

    public static int CountPaid(string zobowiazanieId)
    {
        using var x = Open();
        return Convert.ToInt32(x.Scalar("SELECT COUNT(*) FROM Platnosci WHERE ZobowiazanieId=$id AND Oplacone=1 AND Usuniete=0",
            ("$id", zobowiazanieId)));
    }

    public static void DeleteZobowiazanie(string id)
    {
        using (var x = Open(true))
        {
            long ts = Database.NowMs();
            x.Exec("UPDATE Zobowiazania SET Usuniete=1, Zmieniono=$ts, DoWyslania=1 WHERE Id=$id", ("$ts", ts), ("$id", id));
            x.Exec("UPDATE Platnosci SET Usuniete=1, Auto=0, Zmieniono=$ts, DoWyslania=1 WHERE ZobowiazanieId=$id AND Usuniete=0",
                ("$ts", ts), ("$id", id));
            x.Commit();
        }
        Notify();
    }

    // ------------------------------------------------------------ generowanie płatności

    private static int? GetLastYm(Ctx x)
    {
        var v = x.Scalar("SELECT Wartosc FROM Ustawienia WHERE Klucz=$k", ("$k", KluczOstatniMiesiac));
        return v is string s && int.TryParse(s, out int ym) ? ym : null;
    }

    private static void SetLastYm(Ctx x, int ym) =>
        SetSetting(x, KluczOstatniMiesiac, ym.ToString(CultureInfo.InvariantCulture));

    /// <summary>
    /// Tworzy płatność zobowiązania w danym miesiącu (jeśli coś w nim przypada).
    /// Czas zmiany = czas zmiany zobowiązania, więc płatność utworzona automatycznie nigdy nie wygra
    /// z późniejszą ręczną zmianą (np. oznaczeniem jako opłacona) z innego urządzenia.
    /// </summary>
    /// <param name="revive">true = nadpisz istniejącą nieopłaconą (także usuniętą) pozycję nowymi wartościami.</param>
    private static void GenMonth(Ctx x, Zobowiazanie z, int ym, bool revive)
    {
        var (rok, mies) = FromYm(ym);
        if (z.TerminW(rok, mies) is not DateTime termin) return;

        string onConflict = revive
            ? """
              DO UPDATE SET Termin=excluded.Termin, KwotaGr=excluded.KwotaGr, Usuniete=0, Auto=1,
                  Zmieniono=excluded.Zmieniono, DoWyslania=1
              WHERE Platnosci.Oplacone=0 AND Platnosci.Auto=1
              """
            : "DO NOTHING";

        x.Exec($"""
            INSERT INTO Platnosci (Id, ZobowiazanieId, Rok, Miesiac, Termin, KwotaGr, Oplacone, Auto, Zmieniono, Usuniete, DoWyslania)
            VALUES ($id, $z, $r, $m, $t, $k, 0, 1, $ts, 0, 1)
            ON CONFLICT(Id) {onConflict}
            """, ("$id", Platnosc.MakeId(z.Id, rok, mies)), ("$z", z.Id), ("$r", rok), ("$m", mies),
            ("$t", D(termin)), ("$k", Gr(z.Kwota)), ("$ts", z.Zmieniono));
    }

    /// <summary>
    /// Tworzy płatności dla wszystkich miesięcy od ostatnio wygenerowanego do wskazanego włącznie.
    /// Dzięki temu nawet po dłuższej przerwie w używaniu programu nic nie umknie.
    /// </summary>
    public static void EnsureGenerated(int upToYm)
    {
        bool zmiany;
        using (var x = Open(true))
        {
            int last = GetLastYm(x) ?? (CurrentYm - 1);
            if (upToYm <= last) return;

            var zs = x.Query(ZSelect + " AND z.Aktywne = 1", ReadZ);
            for (int ym = last + 1; ym <= upToYm; ym++)
                foreach (var z in zs) GenMonth(x, z, ym, revive: false);
            SetLastYm(x, upToYm);
            zmiany = zs.Count > 0;
            x.Commit();
        }
        if (zmiany) Notify();
    }

    /// <summary>
    /// Po pobraniu zobowiązań z innego urządzenia: uzupełnia ich płatności do ostatnio wygenerowanego miesiąca
    /// (inne urządzenie mogło wygenerować mniej miesięcy niż to).
    /// </summary>
    internal static void GenerateFor(Ctx x, IEnumerable<string> zobowiazaniaIds)
    {
        var ids = zobowiazaniaIds.ToHashSet();
        if (ids.Count == 0) return;
        int cur = CurrentYm;
        int last = Math.Max(GetLastYm(x) ?? cur, cur);
        foreach (var z in x.Query(ZSelect + " AND z.Aktywne = 1", ReadZ).Where(z => ids.Contains(z.Id)))
            for (int ym = cur; ym <= last; ym++) GenMonth(x, z, ym, revive: false);
    }

    // ------------------------------------------------------------ płatności

    private const string PSelect = """
        SELECT p.Id, p.ZobowiazanieId, p.Rok, p.Miesiac, p.Termin, p.KwotaGr, p.Oplacone, p.DataZaplaty, p.Uwagi,
               z.Nazwa, z.Kategoria, z.Odbiorca, z.NrKonta, d.Imie, z.Miejsce
        FROM Platnosci p
        JOIN Zobowiazania z ON z.Id = p.ZobowiazanieId AND z.Usuniete = 0
        LEFT JOIN Dzieci d ON d.Id = z.DzieckoId AND d.Usuniete = 0
        WHERE p.Usuniete = 0
        """;

    internal static string PSelectSql => PSelect;
    internal static Platnosc ReadPlatnosc(SqliteDataReader r) => ReadP(r);

    private static Platnosc ReadP(SqliteDataReader r) => new()
    {
        Id = r.GetString(0),
        ZobowiazanieId = r.GetString(1),
        Rok = r.GetInt32(2),
        Miesiac = r.GetInt32(3),
        Termin = PD(r.GetString(4)),
        Kwota = Zl(r.GetInt64(5)),
        Oplacone = r.GetInt64(6) != 0,
        DataZaplaty = r.IsDBNull(7) ? null : PD(r.GetString(7)),
        Uwagi = S(r, 8),
        Nazwa = r.GetString(9),
        Kategoria = r.GetString(10),
        Odbiorca = S(r, 11),
        NrKonta = S(r, 12),
        DzieckoImie = S(r, 13),
        Lokalizacja = r.GetString(10) == Slowniki.KatZajecia ? "" : S(r, 14)
    };

    public static List<Platnosc> GetPlatnosciMiesiaca(int rok, int miesiac)
    {
        using var x = Open();
        return x.Query(PSelect + " AND p.Rok=$r AND p.Miesiac=$m ORDER BY p.Oplacone, p.Termin, z.Nazwa",
            ReadP, ("$r", rok), ("$m", miesiac));
    }

    public static List<Platnosc> GetNieoplacone(DateTime? doDnia = null)
    {
        using var x = Open();
        return doDnia is DateTime d
            ? x.Query(PSelect + " AND p.Oplacone=0 AND p.Termin <= $d ORDER BY p.Termin, z.Nazwa", ReadP, ("$d", D(d)))
            : x.Query(PSelect + " AND p.Oplacone=0 ORDER BY p.Termin, z.Nazwa", ReadP);
    }

    public static (int Liczba, decimal Suma) GetZalegle()
    {
        using var x = Open();
        using var cmd = x.Cmd("""
            SELECT COUNT(*), COALESCE(SUM(p.KwotaGr),0)
            FROM Platnosci p JOIN Zobowiazania z ON z.Id = p.ZobowiazanieId AND z.Usuniete = 0
            WHERE p.Usuniete=0 AND p.Oplacone=0 AND p.Termin < $d
            """, ("$d", D(DateTime.Today)));
        using var r = cmd.ExecuteReader();
        r.Read();
        return (r.GetInt32(0), Zl(r.GetInt64(1)));
    }

    public static void UpdatePlatnosc(Platnosc p)
    {
        using (var x = Open())
            x.Exec("""
                UPDATE Platnosci SET Termin=$t, KwotaGr=$k, Oplacone=$o, DataZaplaty=$dz, Uwagi=$u,
                    Auto=0, Zmieniono=$ts, DoWyslania=1
                WHERE Id=$id
                """,
                ("$t", D(p.Termin)), ("$k", Gr(p.Kwota)), ("$o", p.Oplacone ? 1 : 0),
                ("$dz", p.Oplacone ? DN(p.DataZaplaty ?? DateTime.Today) : null),
                ("$u", NullIfEmpty(p.Uwagi)), ("$ts", Database.NowMs()), ("$id", p.Id));
        Notify();
    }

    public static void DeletePlatnosc(string id)
    {
        using (var x = Open())
            x.Exec("UPDATE Platnosci SET Usuniete=1, Auto=0, Zmieniono=$ts, DoWyslania=1 WHERE Id=$id",
                ("$ts", Database.NowMs()), ("$id", id));
        Notify();
    }

    // ------------------------------------------------------------ podsumowania

    public static List<PodsumowanieWiersz> GetPodsumowanieRoku(int rok, bool wgDziecka)
    {
        string grupa = wgDziecka ? "COALESCE(d.Imie, '(bez przypisanego dziecka)')" : "z.Kategoria";
        string filtr = wgDziecka ? " AND z.DzieckoId IS NOT NULL" : "";
        using var x = Open();
        return x.Query($"""
            SELECT {grupa}, p.Miesiac, SUM(p.KwotaGr), SUM(CASE WHEN p.Oplacone=1 THEN p.KwotaGr ELSE 0 END)
            FROM Platnosci p
            JOIN Zobowiazania z ON z.Id = p.ZobowiazanieId AND z.Usuniete = 0
            LEFT JOIN Dzieci d ON d.Id = z.DzieckoId AND d.Usuniete = 0
            WHERE p.Usuniete = 0 AND p.Rok = $r{filtr}
            GROUP BY 1, 2
            ORDER BY 1, 2
            """,
            r => new PodsumowanieWiersz(r.GetString(0), r.GetInt32(1), Zl(r.GetInt64(2)), Zl(r.GetInt64(3))),
            ("$r", rok));
    }
}
