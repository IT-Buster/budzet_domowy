using System.Globalization;

namespace BudzetDomowy.Data;

/// <summary>Wstawia przykładowe dane: dzieci, rachunki, zajęcia oraz historię płatności z 2 poprzednich miesięcy.</summary>
public static class SampleData
{
    public static bool DatabaseHasData()
    {
        using var c = Database.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT (SELECT COUNT(*) FROM Zobowiazania WHERE Usuniete=0) + (SELECT COUNT(*) FROM Dzieci WHERE Usuniete=0)";
        return Convert.ToInt64(cmd.ExecuteScalar()) > 0;
    }

    public static void Insert()
    {
        var today = DateTime.Today;
        // początek: 1 dzień miesiąca sprzed 3 miesięcy (żeby cykle były „w trakcie”)
        DateTime M(int monthsAgo, int day)
        {
            var b = new DateTime(today.Year, today.Month, 1).AddMonths(-monthsAgo);
            return new DateTime(b.Year, b.Month, Math.Min(day, DateTime.DaysInMonth(b.Year, b.Month)));
        }

        string ola = Repo.AddDziecko("Ola");
        string kuba = Repo.AddDziecko("Kuba");

        var lista = new List<Zobowiazanie>
        {
            // --- media i mieszkanie
            Z("Prąd – Tauron (prognoza)", "Prąd", 230m, 1, M(12, 20), "Tauron Sprzedaż sp. z o.o.", "12 1050 0099 7603 1234 5678 9123", uwagi: "kwota zmienna – wg faktury"),
            Z("Gaz – PGNiG", "Gaz", 185m, 1, M(12, 25), "PGNiG Obrót Detaliczny", "34 1240 0004 1111 0000 2222 3333", uwagi: "w zimie wyższe rachunki"),
            Z("Woda i ścieki", "Woda i ścieki", 140m, 2, M(2, 10), "Wodociągi Miejskie", "56 1020 1026 0000 1902 0000 4444"),
            Z("Czynsz – wspólnota", "Czynsz / administracja", 680m, 1, M(12, 10), "Wspólnota Mieszkaniowa Słoneczna 12", "78 1160 2202 0000 0001 2345 6789"),
            Z("Wywóz śmieci", "Wywóz śmieci", 92m, 1, M(12, 15), "Urząd Miasta", "90 1030 1508 0000 0005 5000 1234"),
            Z("Internet + TV", "Internet / TV / telefon", 119.99m, 1, M(12, 20), "UPC / Play", "11 1090 1014 0000 0001 1111 2222"),
            Z("Telefony komórkowe", "Internet / TV / telefon", 85m, 1, M(12, 25), "Orange Polska", "22 1140 2004 0000 3402 7777 8888"),
            // --- zobowiązania finansowe
            Z("Kredyt hipoteczny", "Kredyt / pożyczka", 2150m, 1, M(12, 5), "PKO BP", "33 1020 1026 0000 1111 2222 3333", koniec: today.AddYears(22)),
            Z("OC/AC samochodu", "Ubezpieczenie", 1450m, 12, new DateTime(today.Year, 3, 15), "PZU SA", "44 1240 6247 1111 0000 4444 5555"),
            Z("Ubezpieczenie mieszkania", "Ubezpieczenie", 420m, 12, new DateTime(today.Year, 1, 20), "Warta SA", "55 1030 0019 0109 8530 0004 5678"),
            Z("Netflix", "Abonamenty", 43m, 1, M(12, 12), "Netflix", ""),
            Z("Podatek od nieruchomości", "Podatki i opłaty", 96m, 3, new DateTime(today.Year, 3, 15), "Urząd Miasta", "66 1030 1508 0000 0005 5000 9999"),
            // --- szkoła / przedszkole
            Z("Przedszkole – Kuba", "Szkoła / przedszkole", 450m, 1, M(4, 10), "Przedszkole Miejskie nr 7", "77 1020 1026 0000 7777 0000 1111", dziecko: kuba),
            Z("Obiady w szkole – Ola", "Szkoła / przedszkole", 210m, 1, M(4, 5), "SP nr 5", "88 1020 1026 0000 8888 0000 2222", dziecko: ola),
            Z("Rada rodziców – Ola", "Szkoła / przedszkole", 150m, 12, new DateTime(today.Year, 9, 30), "Rada Rodziców SP nr 5", "99 1020 1026 0000 9999 0000 3333", dziecko: ola),
            // --- zajęcia dzieci
            Zaj("Basen", ola, 180m, 1, M(4, 10), "pon i śr 16:30–17:15", "Aquapark, ul. Sportowa 2", "Szkoła pływania Delfin", "12 1140 2004 0000 3102 1111 0000"),
            Zaj("Angielski", ola, 240m, 1, M(4, 5), "wt i czw 17:00–18:00", "Szkoła językowa Lingua", "Lingua s.c.", "23 1050 1012 1000 0090 3030 4040"),
            Zaj("Taniec nowoczesny", ola, 650m, 6, M(3, 15), "pt 16:00–17:30", "Dom Kultury Zorza", "Dom Kultury Zorza", "34 1240 1112 0000 1111 2222 4444", "płatne za semestr"),
            Zaj("Piłka nożna", kuba, 120m, 1, M(4, 10), "sob 10:00–11:00", "Orlik przy SP 5, trener Marek", "UKS Orlik", "45 1020 1026 0000 1212 3434 5656"),
            Zaj("Robotyka", kuba, 390m, 3, M(2, 1), "czw 15:30–16:30", "Akademia Robotyki", "RoboKids sp. z o.o.", "56 1090 2590 0000 0001 4567 8910"),
        };

        foreach (var z in lista) Repo.SaveZobowiazanie(z);

        AddHistory(lista, today);
    }

    private static Zobowiazanie Z(string nazwa, string kat, decimal kwota, int coIle, DateTime start, string odbiorca, string konto,
        string? dziecko = null, DateTime? koniec = null, string uwagi = "") => new()
    {
        Nazwa = nazwa, Kategoria = kat, Kwota = kwota, CoIleMiesiecy = coIle, DataStartu = start,
        DzienPlatnosci = start.Day, Odbiorca = odbiorca, NrKonta = konto, DzieckoId = dziecko,
        DataKonca = koniec, Uwagi = uwagi
    };

    private static Zobowiazanie Zaj(string nazwa, string dziecko, decimal kwota, int coIle, DateTime start, string kiedy,
        string miejsce, string odbiorca, string konto, string uwagi = "")
    {
        var z = Z(nazwa, "Zajęcia dzieci", kwota, coIle, start, odbiorca, konto, dziecko, KoniecRokuSzkolnego(), uwagi);
        z.Harmonogram = kiedy;
        z.Miejsce = miejsce;
        return z;
    }

    private static DateTime KoniecRokuSzkolnego()
    {
        var d = DateTime.Today;
        return new DateTime(d.Month >= 7 ? d.Year + 1 : d.Year, 6, 30);
    }

    /// <summary>
    /// Historia z 2 poprzednich miesięcy (opłacona, z realistycznie zmiennymi kwotami mediów)
    /// + jedna zaległa płatność, a w bieżącym miesiącu kilka pozycji już opłaconych.
    /// </summary>
    private static void AddHistory(List<Zobowiazanie> lista, DateTime today)
    {
        var rnd = new Random(2026);
        string D(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        long ts = Database.NowMs();
        string[] zmienne = { "Prąd", "Gaz", "Woda i ścieki" };

        using var c = Database.Open();
        using var tx = c.BeginTransaction();

        for (int ago = 2; ago >= 1; ago--)
        {
            var mies = new DateTime(today.Year, today.Month, 1).AddMonths(-ago);
            foreach (var z in lista)
            {
                if (z.TerminW(mies.Year, mies.Month) is not DateTime termin) continue;
                decimal kwota = z.Kwota;
                if (zmienne.Contains(z.Kategoria))
                    kwota = Math.Round(z.Kwota * (decimal)(0.85 + rnd.NextDouble() * 0.35), 2);

                // gaz z poprzedniego miesiąca zostaje nieopłacony – przykład zaległości
                bool zalegla = ago == 1 && z.Kategoria == "Gaz";

                using var cmd = c.CreateCommand();
                cmd.Transaction = tx;
                cmd.CommandText = """
                    INSERT OR IGNORE INTO Platnosci (Id, ZobowiazanieId, Rok, Miesiac, Termin, KwotaGr, Oplacone, DataZaplaty,
                        Auto, Zmieniono, DoWyslania)
                    VALUES ($id, $z, $r, $m, $t, $k, $o, $dz, 0, $ts, 1)
                    """;
                cmd.Parameters.AddWithValue("$id", Platnosc.MakeId(z.Id, mies.Year, mies.Month));
                cmd.Parameters.AddWithValue("$ts", ts);
                cmd.Parameters.AddWithValue("$z", z.Id);
                cmd.Parameters.AddWithValue("$r", mies.Year);
                cmd.Parameters.AddWithValue("$m", mies.Month);
                cmd.Parameters.AddWithValue("$t", D(termin));
                cmd.Parameters.AddWithValue("$k", Repo.Gr(kwota));
                cmd.Parameters.AddWithValue("$o", zalegla ? 0 : 1);
                cmd.Parameters.AddWithValue("$dz", zalegla ? DBNull.Value : D(termin.AddDays(-rnd.Next(0, 4))));
                cmd.ExecuteNonQuery();
            }
        }

        // bieżący miesiąc: kredyt i przedszkole już opłacone
        using (var cmd = c.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = """
                UPDATE Platnosci SET Oplacone = 1, DataZaplaty = $d, Auto = 0, Zmieniono = $ts, DoWyslania = 1
                WHERE Rok = $r AND Miesiac = $m AND Usuniete = 0
                  AND ZobowiazanieId IN (SELECT Id FROM Zobowiazania WHERE Usuniete = 0 AND Nazwa IN ('Kredyt hipoteczny', 'Przedszkole – Kuba', 'Basen'))
                """;
            cmd.Parameters.AddWithValue("$d", D(today));
            cmd.Parameters.AddWithValue("$ts", ts);
            cmd.Parameters.AddWithValue("$r", today.Year);
            cmd.Parameters.AddWithValue("$m", today.Month);
            cmd.ExecuteNonQuery();
        }

        tx.Commit();
        Repo.RaiseChanged();
    }
}
