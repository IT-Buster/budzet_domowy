using System.Globalization;
using System.Text;

namespace BudzetDomowy.Bank;

/// <summary>Propozycja: operacja z wyciągu opłaca płatność z listy rachunków.</summary>
public sealed class Propozycja
{
    public required Operacja Operacja { get; init; }
    public required Platnosc Platnosc { get; init; }
    public int Punkty { get; init; }
    /// <summary>Zgadza się numer konta odbiorcy albo kwota i nazwa – zaznaczone od razu.</summary>
    public bool Pewna { get; init; }
    public string Powod { get; init; } = "";
    /// <summary>Czy użytkownik zatwierdził (w oknie importu).</summary>
    public bool Zatwierdzona { get; set; }
}

/// <summary>
/// Dopasowuje wydatki z wyciągu do nieopłaconych płatności. Punkty:
///   numer konta odbiorcy = konto przy zobowiązaniu  → 50,
///   kwota co do grosza → 30 (do ±20% → 20, tylko gdy zgadza się też konto albo nazwa – rachunki o zmiennej kwocie),
///   nazwa zobowiązania / odbiorcy w tytule lub kontrahencie → 20,
///   minus pół punktu za każdy dzień od terminu.
/// Propozycja od 35 punktów (sama kwota albo sama nazwa to za mało); pewna, gdy zgadza się konto albo kwota i nazwa.
/// Każda operacja i każda płatność może być użyta tylko raz (najlepsze dopasowania najpierw).
/// </summary>
public static class Dopasowanie
{
    private const int Prog = 35;

    /// <summary>Płatność najwyżej tyle dni przed terminem (wcześniej to raczej poprzedni okres)…</summary>
    private const int MaksDniPrzed = 20;
    /// <summary>…i najwyżej tyle dni po terminie (zaległa).</summary>
    private const int MaksDniPo = 35;

    public static List<Propozycja> Znajdz(IEnumerable<Operacja> operacje, IEnumerable<Platnosc> nieoplacone)
    {
        var platnosci = nieoplacone.ToList();
        var kandydaci = new List<Propozycja>();

        foreach (var o in operacje.Where(o => o.Kwota < 0 && o.PlatnoscId is null))
        {
            decimal kwota = -o.Kwota;
            string tekst = Normalizuj(o.Tytul + " " + o.Kontrahent);
            bool przelew = Kategoryzacja.Przelew(o);

            foreach (var p in platnosci)
            {
                int roznica = (o.DataOperacji.Date - p.Termin.Date).Days;
                if (roznica < -MaksDniPrzed || roznica > MaksDniPo) continue;
                int dni = Math.Abs(roznica);

                bool konto = przelew && p.NrKonta.Length > 0 && Konto(p.NrKonta) == Konto(o.NrKonta);
                bool kwotaRowna = kwota == p.Kwota;
                bool kwotaBliska = !kwotaRowna && p.Kwota > 0 && Math.Abs(kwota - p.Kwota) <= p.Kwota * 0.2m;
                bool nazwa = Slowa(p.Nazwa).Concat(Slowa(p.Odbiorca)).Any(s => tekst.Contains(s));

                int pkt = (konto ? 50 : 0) + (kwotaRowna ? 30 : 0) + (kwotaBliska && (konto || nazwa) ? 20 : 0) + (nazwa ? 20 : 0) - dni / 2;
                if (pkt < Prog) continue;

                var powod = new List<string>();
                if (konto) powod.Add("numer konta");
                if (kwotaRowna) powod.Add("kwota");
                else if (kwotaBliska) powod.Add("podobna kwota");
                if (nazwa) powod.Add("nazwa");

                kandydaci.Add(new Propozycja
                {
                    Operacja = o,
                    Platnosc = p,
                    Punkty = pkt,
                    Pewna = konto || (kwotaRowna && nazwa),
                    Powod = string.Join(" + ", powod),
                });
            }
        }

        var wynik = new List<Propozycja>();
        var uzyteOp = new HashSet<string>();
        var uzyteP = new HashSet<string>();
        foreach (var k in kandydaci.OrderByDescending(k => k.Punkty))
        {
            if (!uzyteOp.Add(k.Operacja.Id)) continue;
            if (!uzyteP.Add(k.Platnosc.Id)) { uzyteOp.Remove(k.Operacja.Id); continue; }
            k.Zatwierdzona = k.Pewna;
            wynik.Add(k);
        }
        return wynik.OrderBy(k => k.Operacja.DataOperacji).ToList();
    }

    /// <summary>Ostatnie 26 cyfr (numer IBAN bez „PL”).</summary>
    private static string Konto(string s)
    {
        string c = Wyciag.Cyfry(s);
        return c.Length > 26 ? c[^26..] : c;
    }

    private static readonly HashSet<string> Pomijane = new(StringComparer.Ordinal)
    {
        "SP", "ZOO", "Z", "O", "SA", "SPOLKA", "OPLATA", "OPLATY", "ZA", "I", "W", "NA", "DO", "RACHUNEK", "FAKTURA", "MIESIAC",
        "ZAJECIA", "INNE", "POLSKA", "UL", "ODDZIAL"
    };

    /// <summary>Znaczące słowa (min. 4 litery) z nazwy, bez polskich znaków i form prawnych.</summary>
    private static IEnumerable<string> Slowa(string s) =>
        Normalizuj(s).Split(' ', StringSplitOptions.RemoveEmptyEntries).Where(w => w.Length >= 4 && !Pomijane.Contains(w)).Distinct();

    private static string Normalizuj(string s)
    {
        var sb = new StringBuilder();
        foreach (char c in s.ToUpperInvariant().Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            char d = c == 'Ł' ? 'L' : c;
            sb.Append(char.IsLetterOrDigit(d) ? d : ' ');
        }
        return " " + string.Join(' ', sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries)) + " ";
    }
}
