using System.Diagnostics;
using System.Text;
using BudzetDomowy.Bank;
using ICSharpCode.SharpZipLib.Zip;

namespace BudzetDomowy.Importer;

/// <summary>Brakuje hasła do archiwum ZIP (albo żadne z podanych nie pasuje). Plik NIE jest oznaczany jako przetworzony – po dopisaniu hasła zostanie wczytany.</summary>
public sealed class BrakHaslaException(string komunikat) : Exception(komunikat);

/// <summary>Czegoś brakuje w środowisku (np. programu pdftotext). Plik NIE jest oznaczany jako przetworzony.</summary>
public sealed class BladSrodowiskaException(string komunikat) : Exception(komunikat);

/// <summary>Plik z poczty albo z Dysku → wyciągi: CSV (VeloBank, mBank), ZIP z PDF z VeloBanku, powiadomienie .htm z mBanku.</summary>
public static class Zalaczniki
{
    public sealed record Wynik(List<Wyciag> Wyciagi, List<string> Uwagi);

    /// <param name="hasla">Hasła do ZIP-ów z VeloBanku (po kolei próbowane; hasło zmienia się z datą maila).</param>
    /// <param name="rachunekMbank">Końcówka numeru rachunku z powiadomienia mBanku → pełny numer rachunku z bazy (null, gdy nieznany).</param>
    /// <param name="wlasnyMbank">To samo, ale także dla własnych rachunków mBanku bez wczytanych operacji (rozpoznawanie przelewów własnych).</param>
    /// <param name="znaneRachunki">Rachunki, z których już są operacje – z PDF-ów bierzemy tylko te (konta walutowe i oszczędnościowe pomijamy).</param>
    public static Wynik Wczytaj(string nazwa, byte[] dane, IReadOnlyList<string> hasla,
        Func<string, string?> rachunekMbank, Func<string, string?> wlasnyMbank, ISet<string> znaneRachunki)
    {
        string rozszerzenie = Path.GetExtension(nazwa).ToLowerInvariant();
        var uwagi = new List<string>();
        switch (rozszerzenie)
        {
            case ".csv":
                return new Wynik([Wyciag.Wczytaj(dane)], uwagi);

            case ".htm" or ".html":
            {
                var p = PowiadomienieMbank.Wczytaj(dane, rachunekMbank, wlasnyMbank);
                if (p.Pominiete > 0)
                    uwagi.Add($"pominięto {p.Pominiete} pozycji (karty, konta bez wcześniejszego importu{(p.NieznaneKonta.Count > 0 ? ": " + string.Join(", ", p.NieznaneKonta) : "")})");
                return new Wynik(p.Wyciagi, uwagi);
            }

            case ".zip":
            {
                var wyciagi = new List<Wyciag>();
                foreach (var (nazwaWpisu, bajty) in Rozpakuj(dane, hasla))
                {
                    if (nazwaWpisu.EndsWith(".csv", StringComparison.OrdinalIgnoreCase)) { wyciagi.Add(Wyciag.Wczytaj(bajty)); continue; }
                    if (!nazwaWpisu.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) continue;

                    string tekst = PdfNaTekst(bajty);
                    string waluta = WyciagPdf.Waluta(tekst);
                    if (waluta.Length == 0) { uwagi.Add($"{nazwaWpisu}: to nie wyciąg VeloBanku, pomijam"); continue; }
                    var w = WyciagPdf.Wczytaj(tekst);
                    if (waluta != "PLN") { uwagi.Add($"{nazwaWpisu}: rachunek w {waluta}, pomijam"); continue; }
                    if (!znaneRachunki.Contains(w.Rachunek)) { uwagi.Add($"{nazwaWpisu}: rachunek …{w.Rachunek[^4..]} bez wcześniejszego importu, pomijam"); continue; }
                    wyciagi.Add(w);
                }
                return new Wynik(wyciagi, uwagi);
            }
            default:
                throw new FormatException("nieobsługiwany typ pliku " + rozszerzenie);
        }
    }

    // ------------------------------------------------------------ ZIP z hasłem

    private static List<(string Nazwa, byte[] Dane)> Rozpakuj(byte[] zip, IReadOnlyList<string> hasla)
    {
        var proby = new List<string?> { null };               // najpierw bez hasła (archiwum może nie być szyfrowane)
        proby.AddRange(hasla);
        bool szyfrowane = false;
        foreach (var haslo in proby)
        {
            try
            {
                using var zf = new ZipFile(new MemoryStream(zip)) { Password = haslo };
                var wynik = new List<(string, byte[])>();
                foreach (ZipEntry e in zf)
                {
                    if (!e.IsFile) continue;
                    szyfrowane |= e.IsCrypted;
                    if (e.IsCrypted && haslo is null) throw new ZipException("zaszyfrowane");
                    using var s = zf.GetInputStream(e);
                    using var ms = new MemoryStream();
                    s.CopyTo(ms);
                    wynik.Add((e.Name, ms.ToArray()));
                }
                return wynik;
            }
            catch (ZipException) { szyfrowane = true; }
            catch (InvalidDataException) { szyfrowane = true; }   // zły klucz daje śmieci przy rozpakowaniu
        }
        throw new BrakHaslaException(hasla.Count == 0
            ? "archiwum ZIP jest zaszyfrowane, a hasło nie jest ustawione (plik z hasłem do VeloBanku)"
            : "żadne z podanych haseł nie pasuje do archiwum ZIP");
    }

    // ------------------------------------------------------------ PDF → tekst (poppler: pdftotext -layout)

    private static string PdfNaTekst(byte[] pdf)
    {
        if (pdf.Length < 5 || Encoding.ASCII.GetString(pdf, 0, 5) != "%PDF-") throw new FormatException("plik w ZIP-ie nie jest PDF-em");
        string tmp = Path.Combine(Path.GetTempPath(), "wyciag-" + Guid.NewGuid().ToString("N") + ".pdf");
        File.WriteAllBytes(tmp, pdf);
        try
        {
            var psi = new ProcessStartInfo("pdftotext") { RedirectStandardOutput = true, RedirectStandardError = true, StandardOutputEncoding = Encoding.UTF8 };
            psi.ArgumentList.Add("-layout"); psi.ArgumentList.Add(tmp); psi.ArgumentList.Add("-");
            using var proc = Process.Start(psi) ?? throw new BladSrodowiskaException("nie udało się uruchomić pdftotext");
            var blad = proc.StandardError.ReadToEndAsync();
            string tekst = proc.StandardOutput.ReadToEnd();
            if (!proc.WaitForExit(30_000)) { proc.Kill(true); throw new BladSrodowiskaException("pdftotext nie odpowiedział w 30 s"); }
            if (proc.ExitCode != 0) throw new FormatException("pdftotext: " + blad.Result.Trim());
            return tekst;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            throw new BladSrodowiskaException("brak programu pdftotext w obrazie (pakiet poppler-utils)");
        }
        finally { try { File.Delete(tmp); } catch (IOException) { } }
    }
}
