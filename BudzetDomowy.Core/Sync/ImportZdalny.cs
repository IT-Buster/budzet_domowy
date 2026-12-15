using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace BudzetDomowy.Sync;

/// <summary>Stan importera wyciągów na HP 630 (z serwera budżetu). Czasy w ms od 1970 UTC.</summary>
public sealed record StanImportu(long Zlecono, long Zakonczono, string Wynik, long Widziany, long Teraz)
{
    /// <summary>Importer odezwał się w ciągu ostatnich 3 minut (pyta o zlecenia co pół minuty).</summary>
    public bool ImporterDziala => Teraz - Widziany < 3 * 60_000;
    /// <summary>Ostatnie zlecenie jest już wykonane.</summary>
    public bool Wykonane => Zakonczono >= Zlecono && Zlecono > 0;
    public DateTime? KiedyZakonczono => Zakonczono > 0 ? DateTimeOffset.FromUnixTimeMilliseconds(Zakonczono).LocalDateTime : null;
}

/// <summary>
/// „Sprawdź pocztę i wyciągi teraz”: aplikacja zleca przez serwer budżetu importerowi na HP 630 sprawdzenie
/// Gmaila i folderu „Wyciagi” na Dysku, czeka na wynik i synchronizuje dane. Działa z każdego miejsca
/// (także z telefonu poza domem), bo idzie przez ten sam serwer co synchronizacja i tym samym kluczem.
/// </summary>
public static class ImportZdalny
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };

    private static async Task<StanImportu> WyslijAsync(HttpMethod metoda, string sciezka, string? body = null)
    {
        var s = SyncService.Instance;
        if (!s.Skonfigurowana) throw new InvalidOperationException("Najpierw ustaw synchronizację z serwerem.");
        using var req = new HttpRequestMessage(metoda, s.Url + sciezka);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", s.Klucz);
        if (body != null) req.Content = new StringContent(body, Encoding.UTF8, "application/json");
        using var resp = await Http.SendAsync(req);
        if (resp.StatusCode == HttpStatusCode.Unauthorized) throw new InvalidOperationException("Serwer odrzucił klucz dostępu.");
        if (resp.StatusCode == HttpStatusCode.NotFound) throw new InvalidOperationException("Serwer nie obsługuje jeszcze importu na żądanie (potrzebna nowsza wersja serwera).");
        resp.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await resp.Content.ReadAsByteArrayAsync());
        var r = doc.RootElement;
        long L(string n) => r.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt64() : 0;
        string wynik = r.TryGetProperty("wynik", out var w) && w.ValueKind == JsonValueKind.String ? w.GetString() ?? "" : "";
        return new StanImportu(L("zlecono"), L("zakonczono"), wynik, L("widziany"), L("teraz"));
    }

    public static Task<StanImportu> StanAsync(bool jakoImporter = false) =>
        WyslijAsync(HttpMethod.Get, "/api/import" + (jakoImporter ? "?importer=1" : ""));

    public static Task<StanImportu> ZlecAsync() => WyslijAsync(HttpMethod.Post, "/api/import");

    public static Task<StanImportu> ZapiszWynikAsync(string wynik) =>
        WyslijAsync(HttpMethod.Post, "/api/import/wynik", JsonSerializer.Serialize(new { wynik }));

    /// <summary>
    /// Zleca import, czeka na wynik (najwyżej <paramref name="limit"/>) i synchronizuje dane.
    /// <paramref name="postep"/> dostaje krótkie komunikaty do paska stanu. Zwraca tekst dla użytkownika.
    /// </summary>
    public static async Task<string> SprawdzTerazAsync(Action<string>? postep = null, TimeSpan? limit = null)
    {
        var stan = await ZlecAsync();
        if (!stan.ImporterDziala)
            return "Importer na serwerze domowym (HP 630) nie odzywa się od dłuższego czasu – zlecenie czeka i wykona się, gdy wróci.\n" +
                   "Sprawdź, czy kontener budzet-importer działa.";
        long zlecono = stan.Zlecono;
        var koniec = DateTime.UtcNow + (limit ?? TimeSpan.FromMinutes(3));
        postep?.Invoke("Sprawdzam pocztę i wyciągi na Dysku…");
        while (DateTime.UtcNow < koniec)
        {
            await Task.Delay(3000);
            stan = await StanAsync();
            if (stan.Zakonczono >= zlecono)
            {
                postep?.Invoke("Pobieram nowe dane…");
                await SyncService.Instance.SyncNowAsync();
                return string.IsNullOrWhiteSpace(stan.Wynik) ? "Sprawdzono – nic nowego." : stan.Wynik;
            }
        }
        return "Importer jeszcze pracuje – wynik pojawi się po najbliższej synchronizacji.";
    }
}
