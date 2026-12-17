using System.Globalization;
using System.Text.RegularExpressions;

namespace BudzetDomowy.Bank;

/// <summary>
/// Wyciąg VeloBanku w PDF (załącznik maila „Wyciąg bankowy”, w ZIP-ie zabezpieczonym hasłem).
/// Wejściem jest tekst z <c>pdftotext -layout</c>: kolumny daty, opisu, kwoty i salda zachowują układ z PDF-a.
/// Suma operacji musi zgadzać się z saldem początkowym i końcowym – inaczej wyciąg zostaje odrzucony,
/// zamiast wczytać błędne kwoty.
/// </summary>
public static class WyciagPdf
{
    private static readonly Regex Kwota = new(@"-?\d{1,3}(?: \d{3})*,\d{2}", RegexOptions.Compiled);

    // data księgowania, data transakcji, opis, kwota, saldo (kolumny oddzielone co najmniej dwiema spacjami)
    private static readonly Regex Wiersz = new(
        @"^(\d{4}\.\d{2}\.\d{2})\s+(\d{4}\.\d{2}\.\d{2})\s+(.*?)\s{2,}(-?\d{1,3}(?: \d{3})*,\d{2})\s+(-?\d{1,3}(?: \d{3})*,\d{2})\s*$",
        RegexOptions.Compiled);

    // Wariant awaryjny: przy długim opisie kwota bywa oddzielona od niego jedną spacją. Kwota ujemna jest jednoznaczna;
    // dodatnia nie może zaczynać się „grupą tysięcy” po cyfrze i spacji (np. „… 39904 12,00” zostaje odrzucone –
    // takie wiersze wyłapie kontrola sald).
    private static readonly Regex WierszLuzny = new(
        @"^(\d{4}\.\d{2}\.\d{2})\s+(\d{4}\.\d{2}\.\d{2})\s+(.*\S)\s+(-\d{1,3}(?: \d{3})*,\d{2})\s+(-?\d{1,3}(?: \d{3})*,\d{2})\s*$",
        RegexOptions.Compiled);

    /// <summary>Waluta rachunku z nagłówka wyciągu (np. PLN, EUR); pusta, gdy tekst nie wygląda na wyciąg VeloBanku.</summary>
    public static string Waluta(string tekst)
    {
        var m = Regex.Match(Normalizuj(tekst), @"^Waluta rachunku:\s+(\w{3})", RegexOptions.Multiline);
        return m.Success ? m.Groups[1].Value.ToUpperInvariant() : "";
    }

    public static Wyciag Wczytaj(string tekst)
    {
        var linie = Normalizuj(tekst).Split('\n');
        if (!linie.Any(l => l.Contains("VeloBank", StringComparison.OrdinalIgnoreCase)) || !linie.Any(l => l.StartsWith("Wyciąg nr", StringComparison.Ordinal)))
            throw new FormatException("To nie jest wyciąg VeloBanku w PDF.");

        string rachunek = Cyfry(Po(linie, "Numer rachunku:") ?? Po(linie, "IBAN:") ?? "");
        if (rachunek.Length < 26) throw new FormatException("Brak numeru rachunku w wyciągu PDF.");
        rachunek = rachunek[^26..];

        var w = new Wyciag { Bank = "VeloBank", Rachunek = rachunek };
        decimal? poczatkowe = null, koncowe = null;
        decimal suma = 0;
        Operacja? biezaca = null; string saldoBiezace = ""; var opis = new List<string>();

        void Zamknij()
        {
            if (biezaca is null) return;
            Wypelnij(biezaca, string.Join(' ', opis));
            biezaca.Id = Wyciag.Identyfikator(biezaca, saldoBiezace);
            w.Operacje.Add(biezaca);
            biezaca = null; opis.Clear();
        }

        foreach (var linia in linie)
        {
            var m = Wiersz.Match(linia);
            if (!m.Success) m = WierszLuzny.Match(linia);
            if (m.Success)
            {
                Zamknij();
                var o = new Operacja
                {
                    Bank = w.Bank,
                    Rachunek = rachunek,
                    DataKsiegowania = Data(m.Groups[1].Value),
                    DataOperacji = Data(m.Groups[2].Value) ?? Data(m.Groups[1].Value)!.Value,
                    Kwota = Wyciag.Kwota(m.Groups[4].Value),
                };
                suma += o.Kwota;
                saldoBiezace = m.Groups[5].Value;
                biezaca = o;
                opis.Add(m.Groups[3].Value.Trim());
                continue;
            }

            string t = linia.Trim();
            if (t.StartsWith("Saldo początkowe", StringComparison.OrdinalIgnoreCase)) { Zamknij(); poczatkowe = OstatniaKwota(t); continue; }
            if (t.StartsWith("Saldo końcowe", StringComparison.OrdinalIgnoreCase)) { Zamknij(); koncowe = OstatniaKwota(t); continue; }
            if (t.StartsWith("Obroty", StringComparison.OrdinalIgnoreCase)) { Zamknij(); continue; }

            // ciąg dalszy opisu: wcięty w kolumnie opisu (nagłówki, stopki i podpisy zaczynają się od lewej)
            if (biezaca is not null && t.Length > 0 && linia.Length - linia.TrimStart().Length >= 20) opis.Add(t);
            else if (biezaca is not null && t.Length == 0) { /* pusta linia w opisie – dalej może być ciąg */ }
            else if (biezaca is not null) Zamknij();
        }
        Zamknij();

        if (poczatkowe is null || koncowe is null)
            throw new InvalidDataException("Brak salda początkowego lub końcowego w wyciągu PDF.");
        if (poczatkowe.Value + suma != koncowe.Value)
            throw new InvalidDataException($"Suma operacji ({suma:N2}) nie zgadza się z saldami ({poczatkowe:N2} → {koncowe:N2}) – wyciąg PDF odczytany błędnie.");
        return w;
    }

    // ------------------------------------------------------------ opis operacji

    /// <summary>
    /// Rozbija opis na pola jak w CSV: rodzaj, numer konta, kontrahent, tytuł. Znane układy:
    ///   „Przelew wychodzący zewnętrzny Na rachunek: … Prowadzony na rzecz: … Tytułem: …”,
    ///   „Operacja kartą 5375 xxxx xxxx 2026 na kwotę 3,00 PLN w SKLEP, MIASTO, POL”.
    /// Każdy inny opis trafia w całości do tytułu (nic nie ginie), z rodzajem z początku zdania.
    /// </summary>
    internal static void Wypelnij(Operacja o, string opis)
    {
        opis = Regex.Replace(opis, @"\s+", " ").Trim();

        var karta = Regex.Match(opis, @"^Operacja kartą\b.*? na kwotę [\d ]+,\d{2} \w{3} w (?<sklep>.+)$");
        if (karta.Success)
        {
            o.Rodzaj = "Operacja kartą";
            o.Tytul = karta.Groups["sklep"].Value.Trim();
            return;
        }

        // numer bywa z przedrostkiem PL i bez spacji („Z rachunku: PL00123456780000000000012345”)
        var nr = Regex.Match(opis, @"(?:Na rachunek|Z rachunku|Od rachunku):\s*(?:PL)?\s*((?:\d[\d ]*?){26})(?=\D|$)");
        int znacznik = Regex.Match(opis, @"\s(?:Na rachunek|Z rachunku|Od rachunku):").Index;
        string rodzaj = (nr.Success && znacznik > 0 ? opis[..znacznik] : opis).Trim();
        o.Rodzaj = rodzaj switch
        {
            "Przelew wychodzący zewnętrzny" or "Przelew przychodzący zewnętrzny" => "Przelew krajowy",
            "Przelew wychodzący wewnętrzny" or "Przelew przychodzący wewnętrzny" => "Przelew własny",
            _ => rodzaj.Length > 60 ? rodzaj[..60] : rodzaj,
        };
        if (nr.Success) o.NrKonta = Cyfry(nr.Groups[1].Value);

        // „Prowadzony na rzecz” (przelew wychodzący) albo „Prowadzonego na rzecz” (przychodzący)
        var kto = Regex.Match(opis, @"Prowadzon\w+ na rzecz:\s*(?<k>.*?)(?:\s+Tytułem:\s*(?<t>.*))?$");
        if (kto.Success)
        {
            o.Kontrahent = kto.Groups["k"].Value.Trim().TrimEnd(',', '.', ' ');
            o.Tytul = kto.Groups["t"].Success ? kto.Groups["t"].Value.Trim() : "";
        }
        else
        {
            var tyt = Regex.Match(opis, @"Tytułem:\s*(?<t>.*)$");
            o.Tytul = tyt.Success ? tyt.Groups["t"].Value.Trim() : opis;
        }
    }

    // ------------------------------------------------------------ pomocnicze

    private static string Normalizuj(string t) => t.Replace("\r\n", "\n").Replace('\r', '\n').Replace('\f', '\n').Replace('\u00a0', ' ');

    private static string? Po(string[] linie, string prefiks) =>
        linie.Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith(prefiks, StringComparison.OrdinalIgnoreCase))?[prefiks.Length..];

    private static string Cyfry(string s) => Wyciag.Cyfry(s);

    private static DateTime? Data(string s) =>
        DateTime.TryParseExact(s, "yyyy.MM.dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;

    private static decimal OstatniaKwota(string t)
    {
        var m = Kwota.Matches(t);
        if (m.Count == 0) throw new FormatException("Brak kwoty w linii: " + t);
        return Wyciag.Kwota(m[^1].Value);
    }
}
