using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using BudzetDomowy.Data;

namespace BudzetDomowy;

/// <summary>Najnowsze wydanie z GitHuba.</summary>
public sealed record Wydanie(Version Wersja, string Tag, string Opis, string StronaUrl, PlikWydania? Windows, PlikWydania? Android);

/// <summary>Plik do pobrania z wydania; Sha256 z GitHuba (pole „digest”) – sprawdzany po pobraniu.</summary>
public sealed record PlikWydania(string Nazwa, string Url, long Rozmiar, string? Sha256);

/// <summary>
/// Samoaktualizacja: sprawdza najnowsze wydanie w repozytorium na GitHubie i pobiera plik z weryfikacją SHA-256.
/// Pliki w wydaniu: „BudzetDomowy-X.Y.Z-windows.exe” i „BudzetDomowy-X.Y.Z.apk” (tworzy je skrypt tools/wydanie.ps1).
/// Instalację robi już aplikacja: Windows podmienia swój plik .exe, Android otwiera systemowy instalator.
/// </summary>
public static class Aktualizacje
{
    public const string Repozytorium = "IT-Buster/budzet_domowy";
    private const string KluczOstatnie = "AktualizacjeOstatnieSprawdzenie";
    private const string KluczPominieta = "AktualizacjePominietaWersja";

    private static readonly HttpClient Http = UtworzKlienta();

    private static HttpClient UtworzKlienta()
    {
        var h = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        h.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("BudzetDomowy-aktualizacje", "1.0"));
        return h;
    }

    /// <summary>Wersja X.Y.Z (bez czwartej liczby), żeby porównanie 0.2.0 z 0.2.0.0 dawało równość.</summary>
    public static Version Normalizuj(Version v) => new(v.Major, v.Minor, Math.Max(v.Build, 0));

    /// <summary>Pobiera informację o najnowszym wydaniu. Zwraca null, gdy nie ma wydań albo nie ma internetu.</summary>
    public static async Task<Wydanie?> NajnowszeAsync(CancellationToken ct = default)
    {
        try
        {
            using var resp = await Http.GetAsync($"https://api.github.com/repos/{Repozytorium}/releases/latest", ct);
            if (!resp.IsSuccessStatusCode) return null;
            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStreamAsync(ct));
            var r = doc.RootElement;

            string tag = r.GetProperty("tag_name").GetString() ?? "";
            if (!Version.TryParse(tag.TrimStart('v', 'V'), out var wersja)) return null;

            PlikWydania? win = null, apk = null;
            foreach (var a in r.GetProperty("assets").EnumerateArray())
            {
                string nazwa = a.GetProperty("name").GetString() ?? "";
                string? digest = a.TryGetProperty("digest", out var d) ? d.GetString() : null;
                var plik = new PlikWydania(nazwa, a.GetProperty("browser_download_url").GetString() ?? "", a.GetProperty("size").GetInt64(),
                    digest is not null && digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) ? digest[7..].ToLowerInvariant() : null);
                if (nazwa.EndsWith("-windows.exe", StringComparison.OrdinalIgnoreCase)) win = plik;
                else if (nazwa.EndsWith(".apk", StringComparison.OrdinalIgnoreCase)) apk = plik;
            }

            return new Wydanie(Normalizuj(wersja), tag, r.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "",
                r.GetProperty("html_url").GetString() ?? $"https://github.com/{Repozytorium}/releases", win, apk);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or KeyNotFoundException or IOException)
        {
            return null;
        }
    }

    /// <summary>
    /// Sprawdzenie automatyczne – przy każdym uruchomieniu programu (bez <paramref name="minOdstep"/>), a przy powrocie
    /// aplikacji na telefonie najwyżej co <paramref name="minOdstep"/>. Pomija wersję, którą użytkownik kazał pominąć.
    /// Zwraca wydanie tylko wtedy, gdy jest nowsze niż <paramref name="obecna"/>.
    /// </summary>
    public static async Task<Wydanie?> SprawdzAutomatycznieAsync(Version obecna, TimeSpan? minOdstep = null)
    {
        string? ost = Repo.GetSetting(KluczOstatnie);
        if (minOdstep is TimeSpan odstep && long.TryParse(ost, out long ms)
            && DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - ms < odstep.TotalMilliseconds)
            return null;

        var w = await NajnowszeAsync();
        if (w is null) return null;   // bez internetu – spróbujemy przy następnym starcie
        Repo.SetSetting(KluczOstatnie, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture));

        if (w.Wersja <= Normalizuj(obecna)) return null;
        if (Repo.GetSetting(KluczPominieta) == w.Wersja.ToString()) return null;
        return w;
    }

    public static void Pomin(Wydanie w) => Repo.SetSetting(KluczPominieta, w.Wersja.ToString());

    /// <summary>
    /// Pobiera plik do <paramref name="cel"/> i sprawdza sumę SHA-256 z GitHuba (oraz rozmiar).
    /// Przy niezgodności usuwa plik i rzuca wyjątek – uszkodzony albo podmieniony plik nie zostanie zainstalowany.
    /// </summary>
    public static async Task PobierzAsync(PlikWydania plik, string cel, IProgress<double>? postep = null, CancellationToken ct = default)
    {
        if (!plik.Url.StartsWith("https://github.com/", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Nieoczekiwany adres pliku aktualizacji: " + plik.Url);

        string tmp = cel + ".pobieranie";
        try
        {
            using (var resp = await Http.GetAsync(plik.Url, HttpCompletionOption.ResponseHeadersRead, ct))
            {
                resp.EnsureSuccessStatusCode();
                long total = resp.Content.Headers.ContentLength ?? plik.Rozmiar;
                await using var src = await resp.Content.ReadAsStreamAsync(ct);
                await using var dst = File.Create(tmp);
                using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                var buf = new byte[81920];
                long done = 0;
                int n;
                while ((n = await src.ReadAsync(buf, ct)) > 0)
                {
                    await dst.WriteAsync(buf.AsMemory(0, n), ct);
                    sha.AppendData(buf, 0, n);
                    done += n;
                    if (total > 0) postep?.Report((double)done / total);
                }

                string hash = Convert.ToHexString(sha.GetHashAndReset()).ToLowerInvariant();
                if (plik.Rozmiar > 0 && done != plik.Rozmiar)
                    throw new InvalidDataException($"Pobrany plik ma inny rozmiar niż w wydaniu ({done} zamiast {plik.Rozmiar} bajtów).");
                if (plik.Sha256 is not null && hash != plik.Sha256)
                    throw new InvalidDataException("Suma kontrolna pobranego pliku nie zgadza się z wydaniem na GitHubie – aktualizacja przerwana.");
            }

            if (File.Exists(cel)) File.Delete(cel);
            File.Move(tmp, cel);
        }
        finally
        {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
    }
}
