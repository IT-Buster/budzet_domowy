using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace BudzetDomowy.Bank;

/// <summary>
/// Dzienne „Powiadomienie e-mail” z mBanku (załącznik .htm): lista operacji z jednego dnia w formie krótkich komunikatów.
/// To dane uboższe niż wyciąg CSV – nazwy i tytuły są ucięte, numery kont maskowane (<c>9710...519352</c>), brak salda.
/// Dlatego operacje mają <see cref="Wyciag.Slaby"/> i Id „pw-…”: zostają zastąpione pełnymi z CSV, gdy ten się pojawi.
/// Wczytujemy tylko przelewy; autoryzacje i doładowania kart pomijamy (karta wchodzi z wyciągu po zaksięgowaniu).
/// </summary>
public static class PowiadomienieMbank
{
    public sealed record Wynik(List<Wyciag> Wyciagi, int Pominiete, List<string> NieznaneKonta);

    private static readonly Regex Wiersz = new(
        @"<nobr>\s*(?<godz>\d{2}:\d{2})\s*</nobr>.*?<td class=""td"">(?<tekst>.*?)</td>",
        RegexOptions.Compiled | RegexOptions.Singleline);

    private static readonly Regex Przelew = new(
        @"^mBank: Przelew (?<kier>wych|przych)\. z rach\. (?<z>\S+) na rach\. (?<na>\S+) kwota (?<kwota>\d{1,3}(?: ?\d{3})*,\d{2}) PLN (?:dla|od) (?<reszta>.*?);? ?Dost\. .*$",
        RegexOptions.Compiled | RegexOptions.Singleline);

    /// <param name="rachunekPoKoncowce">Zamienia końcówkę numeru własnego rachunku z komunikatu (np. 12345678) na pełny numer; null, gdy rachunek nie jest znany.</param>
    /// <param name="drugaStrona">Jak wyżej, ale także dla własnych rachunków bez wczytanych operacji – żeby rozpoznać przelew własny.</param>
    public static Wynik Wczytaj(byte[] dane, Func<string, string?> rachunekPoKoncowce, Func<string, string?>? drugaStrona = null)
    {
        string html = Dekoduj(dane);
        var dataM = Regex.Match(html, @"<h1[^>]*>\s*(\d{4}-\d{2}-\d{2})");
        if (!dataM.Success || !html.Contains("Powiadomienie", StringComparison.OrdinalIgnoreCase) || !html.Contains("mBank", StringComparison.OrdinalIgnoreCase))
            throw new FormatException("To nie jest powiadomienie e-mail z mBanku.");
        var data = DateTime.ParseExact(dataM.Groups[1].Value, "yyyy-MM-dd", CultureInfo.InvariantCulture);

        var wyciagi = new Dictionary<string, Wyciag>();
        var nieznane = new SortedSet<string>();
        int pominiete = 0;

        foreach (Match m in Wiersz.Matches(html))
        {
            string godz = m.Groups["godz"].Value;
            string tekst = Regex.Replace(WebUtility.HtmlDecode(Regex.Replace(m.Groups["tekst"].Value, "<[^>]+>", " ")), @"\s+", " ").Trim();

            var p = Przelew.Match(tekst);
            if (!p.Success) { pominiete++; continue; }

            bool wychodzacy = p.Groups["kier"].Value == "wych";
            string wlasny = wychodzacy ? p.Groups["z"].Value : p.Groups["na"].Value;
            string druga = wychodzacy ? p.Groups["na"].Value : p.Groups["z"].Value;

            string? rachunek = rachunekPoKoncowce(Wyciag.Cyfry(wlasny));
            if (rachunek is null) { nieznane.Add(wlasny); pominiete++; continue; }

            // druga strona: pełny numer tylko wtedy, gdy to inny własny rachunek (wtedy to przelew własny)
            string? drugaPelna = Wyciag.Cyfry(druga) is { Length: >= 6 } cd && !druga.Contains("...") ? (drugaStrona ?? rachunekPoKoncowce)(cd) : null;

            var czesci = p.Groups["reszta"].Value.Split(';', 2, StringSplitOptions.TrimEntries);
            decimal kwota = Wyciag.Kwota(p.Groups["kwota"].Value);
            var o = new Operacja
            {
                Bank = "mBank",
                Rachunek = rachunek,
                DataOperacji = data,
                DataKsiegowania = data,
                Rodzaj = drugaPelna is not null ? "PRZELEW WŁASNY"
                    : wychodzacy ? "PRZELEW ZEWNĘTRZNY WYCHODZĄCY" : "PRZELEW ZEWNĘTRZNY PRZYCHODZĄCY",
                Kwota = wychodzacy ? -kwota : kwota,
                Kontrahent = czesci[0],
                Tytul = czesci.Length > 1 ? czesci[1].TrimEnd(';', ' ') : "",
                NrKonta = drugaPelna ?? "",
            };
            o.Id = "pw-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
                string.Join('|', o.Bank, rachunek, data.ToString("yyyy-MM-dd"), godz, o.Kwota.ToString(CultureInfo.InvariantCulture), tekst))))[..30].ToLowerInvariant();

            if (!wyciagi.TryGetValue(rachunek, out var w))
                wyciagi[rachunek] = w = new Wyciag { Bank = "mBank", Rachunek = rachunek, Slaby = true };
            w.Operacje.Add(o);
        }
        return new Wynik(wyciagi.Values.ToList(), pominiete, nieznane.ToList());
    }

    /// <summary>Plik z mBanku to ISO-8859-2 (deklaruje to w meta); inne kodowania też rozpoznajemy po meta.</summary>
    private static string Dekoduj(byte[] b)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        string glowa = Encoding.Latin1.GetString(b, 0, Math.Min(b.Length, 2048));
        var cs = Regex.Match(glowa, @"charset\s*=\s*""?([\w-]+)", RegexOptions.IgnoreCase);
        try { return (cs.Success ? Encoding.GetEncoding(cs.Groups[1].Value) : new UTF8Encoding(false, true)).GetString(b); }
        catch (Exception e) when (e is ArgumentException or DecoderFallbackException) { return Encoding.GetEncoding(28592).GetString(b); }
    }
}
