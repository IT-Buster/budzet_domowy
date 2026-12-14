using System.Globalization;
using BudzetDomowy.Bank;
using Microsoft.Data.Sqlite;

namespace BudzetDomowy.Data;

/// <summary>Operacje z wyciągów bankowych: import, dopasowanie do płatności, lista i podsumowanie wydatków.</summary>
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

    /// <summary>Przygotowuje import: nowe operacje (z kategorią) i propozycje opłacenia płatności.</summary>
    public static (List<Operacja> Nowe, List<Propozycja> Propozycje) Przygotuj(Wyciag w)
    {
        var istniejace = Istniejace(w.Operacje.Select(o => o.Id));
        var nowe = w.Operacje.Where(o => !istniejace.Contains(o.Id)).GroupBy(o => o.Id).Select(g => g.First()).ToList();
        foreach (var o in nowe) o.Kategoria = Kategoryzacja.Kategoria(o);
        var propozycje = Dopasowanie.Znajdz(nowe, Repo.GetNieoplacone());
        return (nowe, propozycje);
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
                dodane += x.Exec("""
                    INSERT INTO Operacje (Id, Bank, Rachunek, DataOperacji, DataKsiegowania, Rodzaj, KwotaGr, Kontrahent, NrKonta,
                        Tytul, Kategoria, PlatnoscId, Zmieniono, Usuniete, DoWyslania)
                    VALUES ($id, $b, $r, $do, $dk, $ro, $k, $ko, $nr, $t, $kat, $p, $ts, 0, 1)
                    ON CONFLICT(Id) DO NOTHING
                    """,
                    ("$id", o.Id), ("$b", o.Bank), ("$r", o.Rachunek), ("$do", D(o.DataOperacji)),
                    ("$dk", o.DataKsiegowania is DateTime dk ? D(dk) : null), ("$ro", o.Rodzaj), ("$k", Repo.Gr(o.Kwota)),
                    ("$ko", o.Kontrahent), ("$nr", o.NrKonta), ("$t", o.Tytul), ("$kat", o.Kategoria), ("$p", o.PlatnoscId), ("$ts", ts));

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
}
