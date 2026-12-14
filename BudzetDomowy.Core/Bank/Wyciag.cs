using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace BudzetDomowy.Bank;

/// <summary>Wczytany plik z historią rachunku.</summary>
public sealed class Wyciag
{
    public string Bank { get; init; } = "";
    public string Rachunek { get; init; } = "";
    public List<Operacja> Operacje { get; } = new();
    /// <summary>Operacje pominięte, bo jeszcze nie zaksięgowane (blokady kartowe) – trafią przy kolejnym imporcie.</summary>
    public int Pominiete { get; set; }

    public DateTime? Od => Operacje.Count == 0 ? null : Operacje.Min(o => o.DataOperacji);
    public DateTime? Do => Operacje.Count == 0 ? null : Operacje.Max(o => o.DataOperacji);

    /// <summary>
    /// Rozpoznaje bank i wczytuje operacje z pliku CSV: VeloBank („Historia rachunku …csv”, UTF-8, przecinki)
    /// albo mBank („Elektroniczne zestawienie operacji”, Windows-1250, średniki).
    /// </summary>
    public static Wyciag Wczytaj(byte[] dane)
    {
        string tekst = Dekoduj(dane);
        var linie = tekst.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');

        if (linie.Take(5).Any(l => l.Contains("mBank", StringComparison.OrdinalIgnoreCase)))
            return MBank(linie);
        if (linie.Length > 0 && linie[0].TrimStart().StartsWith("Numer rachunku", StringComparison.OrdinalIgnoreCase))
            return VeloBank(linie);

        throw new FormatException("Nie rozpoznano formatu pliku. Obsługiwane są historie rachunku w CSV z VeloBanku i mBanku.");
    }

    // ------------------------------------------------------------ kodowanie

    private static readonly Lazy<Encoding> Cp1250 = new(() =>
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding(1250);
    });

    /// <summary>UTF-8 (z BOM albo bez), a jeśli bajty nie są poprawnym UTF-8 – Windows-1250, w którym eksportuje mBank.</summary>
    internal static string Dekoduj(byte[] b)
    {
        if (b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF)
            return Encoding.UTF8.GetString(b, 3, b.Length - 3);
        try { return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(b); }
        catch (DecoderFallbackException) { return Cp1250.Value.GetString(b); }
    }

    // ------------------------------------------------------------ VeloBank

    private static Wyciag VeloBank(string[] linie)
    {
        string rachunek = Cyfry(linie[0].Split(':', 2).ElementAtOrDefault(1) ?? "");
        var w = new Wyciag { Bank = "VeloBank", Rachunek = rachunek };

        int naglowek = Array.FindIndex(linie, l => l.StartsWith("Data ksi", StringComparison.OrdinalIgnoreCase));
        if (naglowek < 0) throw new FormatException("Brak nagłówka kolumn w pliku z VeloBanku.");

        // Data księgowania, Data operacji, Rodzaj operacji, Kwota, Waluta, Dane kontrahenta,
        // Numer rachunku kontrahenta, Tytuł operacji, Saldo po operacji, Waluta
        foreach (var linia in linie.Skip(naglowek + 1))
        {
            if (string.IsNullOrWhiteSpace(linia)) continue;
            var k = Csv(linia, ',');
            if (k.Count < 9) continue;
            if (k[0].Trim().Length == 0) { w.Pominiete++; continue; }   // niezaksięgowana

            var o = new Operacja
            {
                Bank = w.Bank,
                Rachunek = rachunek,
                DataKsiegowania = Data(k[0]),
                DataOperacji = Data(k[1]) ?? Data(k[0])!.Value,
                Rodzaj = k[2].Trim(),
                Kwota = Kwota(k[3]),
                Kontrahent = k[5].Trim(),
                NrKonta = Cyfry(k[6]),
                Tytul = k[7].Trim(),
            };
            o.Id = Identyfikator(o, k[8]);
            w.Operacje.Add(o);
        }
        return w;
    }

    // ------------------------------------------------------------ mBank

    private static Wyciag MBank(string[] linie)
    {
        int i = Array.FindIndex(linie, l => l.StartsWith("#Numer rachunku", StringComparison.OrdinalIgnoreCase));
        string rachunek = i >= 0 && i + 1 < linie.Length ? Cyfry(linie[i + 1]) : "";
        var w = new Wyciag { Bank = "mBank", Rachunek = rachunek };

        int naglowek = Array.FindIndex(linie, l => l.StartsWith("#Data ksi", StringComparison.OrdinalIgnoreCase));
        if (naglowek < 0) throw new FormatException("Brak nagłówka kolumn w pliku z mBanku.");

        // #Data księgowania;#Data operacji;#Opis operacji;#Tytuł;#Nadawca/Odbiorca;#Numer konta;#Kwota;#Saldo po operacji;
        foreach (var linia in linie.Skip(naglowek + 1))
        {
            if (string.IsNullOrWhiteSpace(linia)) break;   // pusta linia kończy listę operacji
            var k = Csv(linia, ';');
            if (k.Count < 8 || Data(k[0]) is null) continue;

            var o = new Operacja
            {
                Bank = w.Bank,
                Rachunek = rachunek,
                DataKsiegowania = Data(k[0]),
                DataOperacji = Data(k[1]) ?? Data(k[0])!.Value,
                Rodzaj = k[2].Trim(),
                Tytul = Spacje(k[3]),
                Kontrahent = Spacje(k[4]),
                NrKonta = Cyfry(k[5]),
                Kwota = Kwota(k[6]),
            };
            o.Id = Identyfikator(o, k[7]);
            w.Operacje.Add(o);
        }
        return w;
    }

    // ------------------------------------------------------------ pomocnicze

    /// <summary>Dzieli wiersz CSV z uwzględnieniem cudzysłowów ("a, b" to jedno pole; "" w środku to cudzysłów).</summary>
    internal static List<string> Csv(string linia, char sep)
    {
        var pola = new List<string>();
        var sb = new StringBuilder();
        bool wCudzyslowie = false;
        for (int i = 0; i < linia.Length; i++)
        {
            char c = linia[i];
            if (wCudzyslowie)
            {
                if (c == '"' && i + 1 < linia.Length && linia[i + 1] == '"') { sb.Append('"'); i++; }
                else if (c == '"') wCudzyslowie = false;
                else sb.Append(c);
            }
            else if (c == '"') wCudzyslowie = true;
            else if (c == sep) { pola.Add(sb.ToString()); sb.Clear(); }
            else sb.Append(c);
        }
        pola.Add(sb.ToString());
        return pola;
    }

    private static DateTime? Data(string s) =>
        DateTime.TryParseExact(s.Trim(), new[] { "yyyy-MM-dd", "dd.MM.yyyy", "dd-MM-yyyy" }, CultureInfo.InvariantCulture,
            DateTimeStyles.None, out var d) ? d : null;

    /// <summary>„-1 928,41”, „-9.50”, „4 282,57” → liczba (spacje i twarde spacje jako separator tysięcy).</summary>
    internal static decimal Kwota(string s)
    {
        string t = new string(s.Where(c => !char.IsWhiteSpace(c) && c != ' ').ToArray()).Replace("PLN", "");
        if (t.Contains(',')) t = t.Replace(".", "").Replace(',', '.');
        return decimal.Parse(t, NumberStyles.Number, CultureInfo.InvariantCulture);
    }

    internal static string Cyfry(string s) => new(s.Where(char.IsDigit).ToArray());

    private static string Spacje(string s) => string.Join(' ', s.Split(' ', StringSplitOptions.RemoveEmptyEntries));

    /// <summary>
    /// Identyfikator z treści operacji. Saldo po operacji odróżnia dwie identyczne operacje z jednego dnia
    /// (np. dwie kawy po 5,50 zł). Data księgowania celowo pominięta – blokada i zaksięgowanie to ta sama operacja.
    /// </summary>
    private static string Identyfikator(Operacja o, string saldo)
    {
        string klucz = string.Join('|', o.Bank, o.Rachunek, o.DataOperacji.ToString("yyyy-MM-dd"),
            o.Kwota.ToString(CultureInfo.InvariantCulture), Cyfry(saldo), o.NrKonta, o.Tytul, o.Kontrahent);
        return "op-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(klucz)))[..32].ToLowerInvariant();
    }
}
