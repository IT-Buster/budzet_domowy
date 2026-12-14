namespace BudzetDomowy;

public class Dziecko
{
    /// <summary>GUID; pusty = jeszcze niezapisane.</summary>
    public string Id { get; set; } = "";
    public string Imie { get; set; } = "";
    public override string ToString() => Imie;
}

/// <summary>Stałe zobowiązanie: rachunek za media, rata, abonament, opłata za zajęcia dziecka itp.</summary>
public class Zobowiazanie
{
    /// <summary>GUID; pusty = nowe zobowiązanie.</summary>
    public string Id { get; set; } = "";
    public string Nazwa { get; set; } = "";
    public string Kategoria { get; set; } = "";
    public decimal Kwota { get; set; }
    public int DzienPlatnosci { get; set; } = 10;
    /// <summary>0 = jednorazowo, 1 = co miesiąc, 3 = kwartalnie, 12 = raz w roku...</summary>
    public int CoIleMiesiecy { get; set; } = 1;
    /// <summary>Data pierwszej płatności (dla jednorazowych: termin płatności).</summary>
    public DateTime DataStartu { get; set; } = DateTime.Today;
    public DateTime? DataKonca { get; set; }
    public string Odbiorca { get; set; } = "";
    public string NrKonta { get; set; } = "";
    public string? DzieckoId { get; set; }
    public string DzieckoImie { get; set; } = "";
    public string Miejsce { get; set; } = "";
    public string Harmonogram { get; set; } = "";
    public bool Aktywne { get; set; } = true;
    public string Uwagi { get; set; } = "";
    /// <summary>Czas ostatniej zmiany (ms od 1970 UTC) – potrzebny przy synchronizacji.</summary>
    public long Zmieniono { get; set; }

    public Zobowiazanie Clone() => (Zobowiazanie)MemberwiseClone();

    /// <summary>Cykl „wybrane miesiące” (np. raty podatku od nieruchomości: III, V, IX, XI) – miesiące zapisane w <see cref="Harmonogram"/>.</summary>
    public const int CyklWybraneMiesiace = -1;

    /// <summary>Lokalizacja rachunku (np. „Grudziądz Łąkowa”) – dla rachunków to samo pole co „miejsce” przy zajęciach.</summary>
    public string Lokalizacja { get => Miejsce; set => Miejsce = value; }

    /// <summary>Miesiące płatności przy cyklu „wybrane miesiące”, np. „3,5,9,11” → {3,5,9,11}.</summary>
    public SortedSet<int> WybraneMiesiace
    {
        get
        {
            var m = new SortedSet<int>();
            foreach (var t in (Harmonogram ?? "").Split(new[] { ',', ';', ' ', '/' }, StringSplitOptions.RemoveEmptyEntries))
                if (int.TryParse(t, out int n) && n is >= 1 and <= 12) m.Add(n);
            return m;
        }
    }

    public static string MiesiaceTekst(IEnumerable<int> m) => string.Join(",", m);

    /// <summary>Średni koszt miesięczny (np. opłata roczna / 12).</summary>
    public decimal KosztMiesieczny => CoIleMiesiecy switch
    {
        CyklWybraneMiesiace => Kwota * WybraneMiesiace.Count / 12m,
        <= 0 => 0,
        _ => Kwota / CoIleMiesiecy
    };

    /// <summary>Zwraca termin płatności w danym miesiącu lub null, jeśli w tym miesiącu nic nie przypada.</summary>
    public DateTime? TerminW(int rok, int miesiac)
    {
        if (!Aktywne) return null;
        int ym = rok * 12 + miesiac - 1;
        int start = DataStartu.Year * 12 + DataStartu.Month - 1;
        if (ym < start) return null;
        if (DataKonca is DateTime k && ym > k.Year * 12 + k.Month - 1) return null;

        if (CoIleMiesiecy == CyklWybraneMiesiace)
        {
            if (!WybraneMiesiace.Contains(miesiac)) return null;
        }
        else if (CoIleMiesiecy <= 0)
            return ym == start ? DataStartu.Date : null;
        else if ((ym - start) % CoIleMiesiecy != 0) return null;


        int dzien = Math.Clamp(DzienPlatnosci, 1, DateTime.DaysInMonth(rok, miesiac));
        return new DateTime(rok, miesiac, dzien);
    }
}

/// <summary>Konkretna płatność do wykonania w danym miesiącu.</summary>
public class Platnosc
{
    /// <summary>Stały identyfikator „{ZobowiazanieId}:{rrrr-mm}”, ten sam na każdym urządzeniu.</summary>
    public string Id { get; set; } = "";
    public string ZobowiazanieId { get; set; } = "";
    public int Rok { get; set; }
    public int Miesiac { get; set; }
    public DateTime Termin { get; set; }
    public decimal Kwota { get; set; }
    public bool Oplacone { get; set; }
    public DateTime? DataZaplaty { get; set; }
    public string Uwagi { get; set; } = "";

    // dane z zobowiązania (tylko do odczytu)
    public string Nazwa { get; set; } = "";
    public string Kategoria { get; set; } = "";
    public string Odbiorca { get; set; } = "";
    public string NrKonta { get; set; } = "";
    public string DzieckoImie { get; set; } = "";
    /// <summary>Lokalizacja z rachunku (np. „Radzymin Tetmajera”).</summary>
    public string Lokalizacja { get; set; } = "";

    public Platnosc Clone() => (Platnosc)MemberwiseClone();

    public bool PoTerminie => !Oplacone && Termin.Date < DateTime.Today;
    public bool Wkrotce => !Oplacone && !PoTerminie && Termin.Date <= DateTime.Today.AddDays(3);

    public static string MakeId(string zobowiazanieId, int rok, int miesiac) => $"{zobowiazanieId}:{rok:0000}-{miesiac:00}";
}

public record PodsumowanieWiersz(string Grupa, int Miesiac, decimal Zaplanowane, decimal Zaplacone);

/// <summary>Operacja z wyciągu bankowego (zakup, przelew, wpływ…).</summary>
public class Operacja
{
    /// <summary>Stały identyfikator liczony z treści operacji – ten sam przy ponownym imporcie, więc nic się nie dubluje.</summary>
    public string Id { get; set; } = "";
    public string Bank { get; set; } = "";
    /// <summary>Numer własnego rachunku, z którego pochodzi wyciąg.</summary>
    public string Rachunek { get; set; } = "";
    public DateTime DataOperacji { get; set; }
    public DateTime? DataKsiegowania { get; set; }
    /// <summary>Rodzaj operacji wg banku, np. „Operacja kartą”, „BLIK ZAKUP NFC”, „Przelew krajowy”.</summary>
    public string Rodzaj { get; set; } = "";
    /// <summary>Ujemna = wydatek, dodatnia = wpływ.</summary>
    public decimal Kwota { get; set; }
    public string Kontrahent { get; set; } = "";
    public string NrKonta { get; set; } = "";
    public string Tytul { get; set; } = "";
    public string Kategoria { get; set; } = "";
    /// <summary>Płatność z listy rachunków opłacona tą operacją (albo pusty).</summary>
    public string? PlatnoscId { get; set; }

    /// <summary>Krótki opis do list: przy przelewach odbiorca (i tytuł), przy zakupach sklep z tytułu.</summary>
    public string Opis
    {
        get
        {
            string kto = Kontrahent.Split('|')[0].Trim();
            bool przelew = Rodzaj.Contains("przelew", StringComparison.OrdinalIgnoreCase) || Rodzaj.Contains("P2P", StringComparison.OrdinalIgnoreCase);
            if (przelew && kto.Length > 0 && !kto.Contains("VeloBank", StringComparison.OrdinalIgnoreCase))
                return Tytul.Length > 0 && !Tytul.StartsWith("PRZELEW ŚRODKÓW", StringComparison.OrdinalIgnoreCase) ? $"{kto} – {Tytul}" : kto;
            return Tytul.Length > 0 ? Tytul : kto;
        }
    }

    public bool Wydatek => Kwota < 0;
}

/// <summary>Suma operacji w jednej kategorii.</summary>
public record KategoriaSuma(string Kategoria, decimal Suma, int Liczba);
