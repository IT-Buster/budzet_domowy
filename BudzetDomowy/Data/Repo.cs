using System.Globalization;
using Microsoft.Data.Sqlite;

namespace BudzetDomowy.Data;

/// <summary>Wszystkie operacje na bazie danych.</summary>
public static class Repo
{
    private const string DF = "yyyy-MM-dd";
    private const string KluczOstatniMiesiac = "OstatniWygenerowanyMiesiac";

    // ------------------------------------------------------------ pomocnicze

    private sealed class Ctx : IDisposable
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

    private static Ctx Open(bool tx = false) => new(tx);

    private static string D(DateTime d) => d.ToString(DF, CultureInfo.InvariantCulture);
    private static DateTime PD(string s) => DateTime.ParseExact(s, DF, CultureInfo.InvariantCulture);
    private static string? DN(DateTime? d) => d is DateTime x ? D(x) : null;
    private static long Gr(decimal kwota) => (long)Math.Round(kwota * 100m, MidpointRounding.AwayFromZero);
    private static decimal Zl(long gr) => gr / 100m;
    private static string S(SqliteDataReader r, int i) => r.IsDBNull(i) ? "" : r.GetString(i);
    private static string? NullIfEmpty(string s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();

    public static int Ym(int rok, int miesiac) => rok * 12 + miesiac - 1;
    public static (int Rok, int Miesiac) FromYm(int ym) => (ym / 12, ym % 12 + 1);
    public static int CurrentYm => Ym(DateTime.Today.Year, DateTime.Today.Month);

    // ------------------------------------------------------------ dzieci

    public static List<Dziecko> GetDzieci()
    {
        using var x = Open();
        return x.Query("SELECT Id, Imie FROM Dzieci ORDER BY Imie",
            r => new Dziecko { Id = r.GetInt32(0), Imie = r.GetString(1) });
    }

    public static void AddDziecko(string imie)
    {
        using var x = Open();
        x.Exec("INSERT INTO Dzieci (Imie) VALUES ($i)", ("$i", imie.Trim()));
    }

    public static void RenameDziecko(int id, string imie)
    {
        using var x = Open();
        x.Exec("UPDATE Dzieci SET Imie=$i WHERE Id=$id", ("$i", imie.Trim()), ("$id", id));
    }

    public static void DeleteDziecko(int id)
    {
        using var x = Open();
        x.Exec("DELETE FROM Dzieci WHERE Id=$id", ("$id", id));
    }

    // ------------------------------------------------------------ zobowiązania

    private const string ZSelect = """
        SELECT z.Id, z.Nazwa, z.Kategoria, z.KwotaGr, z.DzienPlatnosci, z.CoIleMiesiecy,
               z.DataStartu, z.DataKonca, z.Odbiorca, z.NrKonta, z.DzieckoId, z.Miejsce,
               z.Harmonogram, z.Aktywne, z.Uwagi, d.Imie
        FROM Zobowiazania z
        LEFT JOIN Dzieci d ON d.Id = z.DzieckoId
        """;

    private static Zobowiazanie ReadZ(SqliteDataReader r) => new()
    {
        Id = r.GetInt32(0),
        Nazwa = r.GetString(1),
        Kategoria = r.GetString(2),
        Kwota = Zl(r.GetInt64(3)),
        DzienPlatnosci = r.GetInt32(4),
        CoIleMiesiecy = r.GetInt32(5),
        DataStartu = PD(r.GetString(6)),
        DataKonca = r.IsDBNull(7) ? null : PD(r.GetString(7)),
        Odbiorca = S(r, 8),
        NrKonta = S(r, 9),
        DzieckoId = r.IsDBNull(10) ? null : r.GetInt32(10),
        Miejsce = S(r, 11),
        Harmonogram = S(r, 12),
        Aktywne = r.GetInt64(13) != 0,
        Uwagi = S(r, 14),
        DzieckoImie = S(r, 15)
    };

    public static List<Zobowiazanie> GetZobowiazania()
    {
        using var x = Open();
        return x.Query(ZSelect + " ORDER BY z.Aktywne DESC, z.Kategoria, z.Nazwa", ReadZ);
    }

    /// <summary>Zapisuje zobowiązanie i przelicza jego nieopłacone płatności od bieżącego miesiąca.</summary>
    public static int SaveZobowiazanie(Zobowiazanie z)
    {
        using var x = Open(true);
        var ps = new (string, object?)[]
        {
            ("$n", z.Nazwa.Trim()), ("$k", z.Kategoria.Trim()), ("$kw", Gr(z.Kwota)),
            ("$dz", z.DzienPlatnosci), ("$c", z.CoIleMiesiecy), ("$ds", D(z.DataStartu)),
            ("$dk", DN(z.DataKonca)), ("$o", NullIfEmpty(z.Odbiorca)), ("$nr", NullIfEmpty(z.NrKonta)),
            ("$dzi", z.DzieckoId), ("$m", NullIfEmpty(z.Miejsce)), ("$h", NullIfEmpty(z.Harmonogram)),
            ("$a", z.Aktywne ? 1 : 0), ("$u", NullIfEmpty(z.Uwagi)), ("$id", z.Id)
        };

        if (z.Id == 0)
        {
            x.Exec("""
                INSERT INTO Zobowiazania (Nazwa, Kategoria, KwotaGr, DzienPlatnosci, CoIleMiesiecy, DataStartu,
                    DataKonca, Odbiorca, NrKonta, DzieckoId, Miejsce, Harmonogram, Aktywne, Uwagi)
                VALUES ($n, $k, $kw, $dz, $c, $ds, $dk, $o, $nr, $dzi, $m, $h, $a, $u)
                """, ps);
            z.Id = Convert.ToInt32(x.Scalar("SELECT last_insert_rowid()"));
        }
        else
        {
            x.Exec("""
                UPDATE Zobowiazania SET Nazwa=$n, Kategoria=$k, KwotaGr=$kw, DzienPlatnosci=$dz, CoIleMiesiecy=$c,
                    DataStartu=$ds, DataKonca=$dk, Odbiorca=$o, NrKonta=$nr, DzieckoId=$dzi, Miejsce=$m,
                    Harmonogram=$h, Aktywne=$a, Uwagi=$u
                WHERE Id=$id
                """, ps);
        }

        Regenerate(x, z);
        x.Commit();
        return z.Id;
    }

    /// <summary>
    /// Usuwa nieopłacone płatności zobowiązania od bieżącego miesiąca i tworzy je na nowo wg aktualnych ustawień.
    /// Opłacone pozycje (historia) pozostają nietknięte.
    /// </summary>
    private static void Regenerate(Ctx x, Zobowiazanie z)
    {
        int cur = CurrentYm;
        int from = cur;
        // jednorazową płatność z niedawnej przeszłości też warto zarejestrować jako zaległą
        int startYm = Ym(z.DataStartu.Year, z.DataStartu.Month);
        if (z.CoIleMiesiecy <= 0 && startYm < cur && startYm >= cur - 12) from = startYm;

        x.Exec("DELETE FROM Platnosci WHERE ZobowiazanieId=$id AND Oplacone=0 AND (Rok*12+Miesiac-1) >= $f",
            ("$id", z.Id), ("$f", from));

        int last = Math.Max(GetLastYm(x) ?? cur, cur);
        for (int ym = from; ym <= last; ym++) GenMonth(x, new[] { z }, ym);
    }

    public static int CountPaid(int zobowiazanieId)
    {
        using var x = Open();
        return Convert.ToInt32(x.Scalar("SELECT COUNT(*) FROM Platnosci WHERE ZobowiazanieId=$id AND Oplacone=1",
            ("$id", zobowiazanieId)));
    }

    public static void DeleteZobowiazanie(int id)
    {
        using var x = Open();
        x.Exec("DELETE FROM Zobowiazania WHERE Id=$id", ("$id", id));
    }

    // ------------------------------------------------------------ generowanie płatności

    private static int? GetLastYm(Ctx x)
    {
        var v = x.Scalar("SELECT Wartosc FROM Ustawienia WHERE Klucz=$k", ("$k", KluczOstatniMiesiac));
        return v is string s && int.TryParse(s, out int ym) ? ym : null;
    }

    private static void SetLastYm(Ctx x, int ym) =>
        x.Exec("INSERT INTO Ustawienia (Klucz, Wartosc) VALUES ($k, $v) ON CONFLICT(Klucz) DO UPDATE SET Wartosc=$v",
            ("$k", KluczOstatniMiesiac), ("$v", ym.ToString(CultureInfo.InvariantCulture)));

    private static void GenMonth(Ctx x, IEnumerable<Zobowiazanie> zs, int ym)
    {
        var (rok, mies) = FromYm(ym);
        foreach (var z in zs)
        {
            if (z.TerminW(rok, mies) is not DateTime termin) continue;
            x.Exec("""
                INSERT OR IGNORE INTO Platnosci (ZobowiazanieId, Rok, Miesiac, Termin, KwotaGr)
                VALUES ($z, $r, $m, $t, $k)
                """, ("$z", z.Id), ("$r", rok), ("$m", mies), ("$t", D(termin)), ("$k", Gr(z.Kwota)));
        }
    }

    /// <summary>
    /// Tworzy płatności dla wszystkich miesięcy od ostatnio wygenerowanego do wskazanego włącznie.
    /// Dzięki temu nawet po dłuższej przerwie w używaniu programu nic nie umknie.
    /// </summary>
    public static void EnsureGenerated(int upToYm)
    {
        using var x = Open(true);
        int last = GetLastYm(x) ?? (CurrentYm - 1);
        if (upToYm <= last) return;

        var zs = x.Query(ZSelect + " WHERE z.Aktywne = 1", ReadZ);
        for (int ym = last + 1; ym <= upToYm; ym++) GenMonth(x, zs, ym);
        SetLastYm(x, upToYm);
        x.Commit();
    }

    // ------------------------------------------------------------ płatności

    private const string PSelect = """
        SELECT p.Id, p.ZobowiazanieId, p.Rok, p.Miesiac, p.Termin, p.KwotaGr, p.Oplacone, p.DataZaplaty, p.Uwagi,
               z.Nazwa, z.Kategoria, z.Odbiorca, z.NrKonta, d.Imie
        FROM Platnosci p
        JOIN Zobowiazania z ON z.Id = p.ZobowiazanieId
        LEFT JOIN Dzieci d ON d.Id = z.DzieckoId
        """;

    private static Platnosc ReadP(SqliteDataReader r) => new()
    {
        Id = r.GetInt32(0),
        ZobowiazanieId = r.GetInt32(1),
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
        DzieckoImie = S(r, 13)
    };

    public static List<Platnosc> GetPlatnosciMiesiaca(int rok, int miesiac)
    {
        using var x = Open();
        return x.Query(PSelect + " WHERE p.Rok=$r AND p.Miesiac=$m ORDER BY p.Oplacone, p.Termin, z.Nazwa",
            ReadP, ("$r", rok), ("$m", miesiac));
    }

    public static List<Platnosc> GetNieoplacone(DateTime? doDnia = null)
    {
        using var x = Open();
        return doDnia is DateTime d
            ? x.Query(PSelect + " WHERE p.Oplacone=0 AND p.Termin <= $d ORDER BY p.Termin, z.Nazwa", ReadP, ("$d", D(d)))
            : x.Query(PSelect + " WHERE p.Oplacone=0 ORDER BY p.Termin, z.Nazwa", ReadP);
    }

    public static (int Liczba, decimal Suma) GetZalegle()
    {
        using var x = Open();
        using var cmd = x.Cmd("SELECT COUNT(*), COALESCE(SUM(KwotaGr),0) FROM Platnosci WHERE Oplacone=0 AND Termin < $d",
            ("$d", D(DateTime.Today)));
        using var r = cmd.ExecuteReader();
        r.Read();
        return (r.GetInt32(0), Zl(r.GetInt64(1)));
    }

    public static void UpdatePlatnosc(Platnosc p)
    {
        using var x = Open();
        x.Exec("UPDATE Platnosci SET Termin=$t, KwotaGr=$k, Oplacone=$o, DataZaplaty=$dz, Uwagi=$u WHERE Id=$id",
            ("$t", D(p.Termin)), ("$k", Gr(p.Kwota)), ("$o", p.Oplacone ? 1 : 0),
            ("$dz", p.Oplacone ? DN(p.DataZaplaty ?? DateTime.Today) : null),
            ("$u", NullIfEmpty(p.Uwagi)), ("$id", p.Id));
    }

    public static void DeletePlatnosc(int id)
    {
        using var x = Open();
        x.Exec("DELETE FROM Platnosci WHERE Id=$id", ("$id", id));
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
            JOIN Zobowiazania z ON z.Id = p.ZobowiazanieId
            LEFT JOIN Dzieci d ON d.Id = z.DzieckoId
            WHERE p.Rok = $r{filtr}
            GROUP BY 1, 2
            ORDER BY 1, 2
            """,
            r => new PodsumowanieWiersz(r.GetString(0), r.GetInt32(1), Zl(r.GetInt64(2)), Zl(r.GetInt64(3))),
            ("$r", rok));
    }
}
