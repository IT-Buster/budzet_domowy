using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using BudzetDomowy.Data;

namespace BudzetDomowy.Sync;

public enum SyncState { Wylaczona, Trwa, Ok, Offline, Blad }

/// <summary>
/// Synchronizacja lokalnej bazy z serwerem (Cloudflare Worker + D1).
///
/// Jedno zapytanie POST /api/sync wysyła lokalne zmiany (wiersze z DoWyslania=1) i odbiera wszystko,
/// co zmieniło się na serwerze od ostatniego razu (wg licznika „kursor”). Serwer rozstrzyga konflikty:
/// wygrywa późniejsza zmiana, a płatność utworzona automatycznie nie nadpisuje opłaconej.
/// Bez internetu aplikacja działa normalnie, a zmiany czekają w lokalnej bazie.
/// </summary>
public sealed class SyncService
{
    public static SyncService Instance { get; } = new();

    private const string KluczUrl = "SyncUrl";
    private const string KluczKlucz = "SyncKlucz";
    private const string KluczKursor = "SyncKursor";
    private const int MaxWierszy = 200;

    private static readonly TimeSpan Okres = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan Zwloka = TimeSpan.FromSeconds(3);

    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(30) };
    private readonly SemaphoreSlim _lock = new(1, 1);
    private Timer? _okresowy, _poZmianie;
    private volatile bool _jeszczeRaz;

    /// <summary>Zmiana stanu (może przyjść z wątku w tle).</summary>
    public event Action? StatusChanged;
    /// <summary>Pobrano zmiany z innego urządzenia – trzeba odświeżyć widok (może przyjść z wątku w tle).</summary>
    public event Action? DataChanged;

    public SyncState State { get; private set; } = SyncState.Wylaczona;
    public string StatusText { get; private set; } = "Synchronizacja wyłączona";
    public DateTime? OstatniaUdana { get; private set; }

    public string Url => Repo.GetSetting(KluczUrl) ?? "";
    public string Klucz => Repo.GetSetting(KluczKlucz) ?? "";
    public bool Skonfigurowana => Url.Length > 0 && Klucz.Length > 0;

    // ------------------------------------------------------------ konfiguracja

    /// <summary>Zapisuje adres serwera i klucz. Po zmianie serwera wszystkie dane zostaną wysłane od nowa.</summary>
    public void Configure(string url, string klucz)
    {
        url = url.Trim().TrimEnd('/');
        if (url.Length > 0 && !url.Contains("://")) url = "https://" + url;
        bool innySerwer = !string.Equals(url, Url, StringComparison.OrdinalIgnoreCase);

        using (var x = Repo.Open(true))
        {
            Repo.SetSetting(x, KluczUrl, url);
            Repo.SetSetting(x, KluczKlucz, klucz.Trim());
            if (innySerwer)
            {
                Repo.SetSetting(x, KluczKursor, "0");
                foreach (var t in Tabele) x.Exec($"UPDATE {t.Nazwa} SET DoWyslania=1");
            }
            x.Commit();
        }

        if (!Skonfigurowana) SetStatus(SyncState.Wylaczona, "Synchronizacja wyłączona");
        else RequestSync(TimeSpan.Zero);
    }

    /// <summary>Uruchamia synchronizację w tle: zaraz po starcie, kilka sekund po każdej zmianie i co 2 minuty.</summary>
    public void Start()
    {
        if (_okresowy != null) return;
        _poZmianie = new Timer(_ => _ = SyncNowAsync());
        _okresowy = new Timer(_ => _ = SyncNowAsync(), null, TimeSpan.Zero, Okres);
        Repo.Changed += () => RequestSync(Zwloka);
    }

    public void RequestSync(TimeSpan delay) => _poZmianie?.Change(delay, Timeout.InfiniteTimeSpan);

    public int LiczbaDoWyslania()
    {
        using var x = Repo.Open();
        return Convert.ToInt32(x.Scalar("SELECT " + string.Join(" + ",
            Tabele.Select(t => $"(SELECT COUNT(*) FROM {t.Nazwa} WHERE DoWyslania=1)"))));
    }

    // ------------------------------------------------------------ synchronizacja

    /// <summary>Synchronizuje teraz. Zwraca true, jeśli się udało.</summary>
    public async Task<bool> SyncNowAsync()
    {
        if (!Skonfigurowana)
        {
            SetStatus(SyncState.Wylaczona, "Synchronizacja wyłączona");
            return false;
        }
        if (!await _lock.WaitAsync(0))
        {
            _jeszczeRaz = true;
            return false;
        }

        bool ok = false;
        try
        {
            do
            {
                _jeszczeRaz = false;
                SetStatus(SyncState.Trwa, "Synchronizacja...");
                ok = await SyncCoreAsync();
            } while (_jeszczeRaz && ok);
        }
        finally { _lock.Release(); }
        return ok;
    }

    private async Task<bool> SyncCoreAsync()
    {
        string url = Url, klucz = Klucz;
        bool pobranoZmiany = false;
        try
        {
            for (int runda = 0; runda < 50; runda++)
            {
                var (body, wyslane, wiecej) = BuildRequest();

                using var req = new HttpRequestMessage(HttpMethod.Post, url + "/api/sync")
                {
                    Content = new ByteArrayContent(body) { Headers = { ContentType = new MediaTypeHeaderValue("application/json") } }
                };
                req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", klucz);

                using var resp = await _http.SendAsync(req);
                if (resp.StatusCode == HttpStatusCode.Unauthorized)
                {
                    SetStatus(SyncState.Blad, "Serwer odrzucił klucz dostępu – sprawdź ustawienia synchronizacji");
                    return false;
                }
                if (!resp.IsSuccessStatusCode)
                {
                    string err = await resp.Content.ReadAsStringAsync();
                    SetStatus(SyncState.Blad, $"Błąd serwera ({(int)resp.StatusCode}): {Skroc(err)}");
                    return false;
                }

                using var doc = JsonDocument.Parse(await resp.Content.ReadAsByteArrayAsync());
                pobranoZmiany |= ApplyResponse(doc.RootElement, wyslane, out bool noweLokalne);

                if (!wiecej && !noweLokalne) break;
            }

            OstatniaUdana = DateTime.Now;
            int czeka = LiczbaDoWyslania();
            SetStatus(SyncState.Ok, czeka == 0
                ? $"Zsynchronizowano {OstatniaUdana:HH:mm}"
                : $"Zsynchronizowano {OstatniaUdana:HH:mm} (czeka: {czeka})");
            return true;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
        {
            int czeka = LiczbaDoWyslania();
            SetStatus(SyncState.Offline, czeka == 0
                ? "Brak połączenia z serwerem – dane z ostatniej synchronizacji"
                : $"Brak połączenia z serwerem – {czeka} zmian zapisanych lokalnie, wyślę je później");
            return false;
        }
        catch (Exception ex)
        {
            SetStatus(SyncState.Blad, "Błąd synchronizacji: " + ex.Message);
            return false;
        }
        finally
        {
            if (pobranoZmiany) DataChanged?.Invoke();
        }
    }

    /// <summary>Buduje treść zapytania: kursor + zmienione lokalnie wiersze (najwyżej <see cref="MaxWierszy"/> na tabelę).</summary>
    private static (byte[] Body, Dictionary<string, long> Wyslane, bool Wiecej) BuildRequest()
    {
        var wyslane = new Dictionary<string, long>();
        bool wiecej = false;
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        using (var x = Repo.Open())
        {
            w.WriteStartObject();
            w.WriteNumber("since", long.TryParse(x.Scalar("SELECT Wartosc FROM Ustawienia WHERE Klucz=$k", ("$k", KluczKursor)) as string, out long k) ? k : 0);

            foreach (var t in Tabele)
            {
                w.WriteStartArray(t.Json);
                using var cmd = x.Cmd($"SELECT {string.Join(", ", t.Kolumny)} FROM {t.Nazwa} WHERE DoWyslania=1 LIMIT {MaxWierszy + 1}");
                using var r = cmd.ExecuteReader();
                int n = 0;
                while (r.Read())
                {
                    if (++n > MaxWierszy) { wiecej = true; break; }
                    w.WriteStartObject();
                    for (int i = 0; i < t.Kolumny.Length; i++)
                    {
                        w.WritePropertyName(t.Kolumny[i]);
                        if (r.IsDBNull(i)) w.WriteNullValue();
                        else if (r.GetFieldType(i) == typeof(long)) w.WriteNumberValue(r.GetInt64(i));
                        else w.WriteStringValue(r.GetString(i));
                    }
                    w.WriteEndObject();
                    wyslane[t.Nazwa + "|" + r.GetString(0)] = r.GetInt64(t.IndeksZmieniono);
                }
                w.WriteEndArray();
            }
            w.WriteEndObject();
        }
        return (ms.ToArray(), wyslane, wiecej);
    }

    /// <summary>
    /// Zapisuje wiersze odebrane z serwera. Wiersz zmieniony lokalnie w trakcie synchronizacji (inny czas zmiany niż wysłany)
    /// zostaje – pójdzie w następnej rundzie. Zwraca true, jeśli zmieniło się coś, co widać w aplikacji.
    /// </summary>
    private static bool ApplyResponse(JsonElement root, Dictionary<string, long> wyslane, out bool noweLokalne)
    {
        bool widoczne = false;
        var noweZobowiazania = new List<string>();

        using var x = Repo.Open(true);
        foreach (var t in Tabele)
        {
            if (!root.TryGetProperty(t.Json, out var rows)) continue;

            string cols = string.Join(", ", t.Kolumny);
            string vals = string.Join(", ", t.Kolumny.Select((_, i) => "$p" + i));
            string set = string.Join(", ", t.Kolumny.Skip(1).Select(c => $"{c}=excluded.{c}"));
            string sql = $"""
                INSERT INTO {t.Nazwa} ({cols}, DoWyslania) VALUES ({vals}, 0)
                ON CONFLICT(Id) DO UPDATE SET {set}, DoWyslania=0
                WHERE {t.Nazwa}.DoWyslania=0 OR {t.Nazwa}.Zmieniono = $wyslany
                """;

            foreach (var row in rows.EnumerateArray())
            {
                using var cmd = x.Cmd(sql);
                for (int i = 0; i < t.Kolumny.Length; i++)
                    cmd.Parameters.AddWithValue("$p" + i, row.TryGetProperty(t.Kolumny[i], out var v) ? ToDb(v) : DBNull.Value);
                string id = row.GetProperty("Id").GetString()!;
                bool echo = wyslane.TryGetValue(t.Nazwa + "|" + id, out long ts);
                cmd.Parameters.AddWithValue("$wyslany", echo ? ts : DBNull.Value);

                if (cmd.ExecuteNonQuery() > 0)
                {
                    // własna zmiana wróciła z serwera bez zmian – widok jest aktualny
                    bool wlasna = echo && row.GetProperty("Zmieniono").GetInt64() == ts;
                    if (!wlasna) widoczne = true;
                    if (t.Nazwa == "Zobowiazania" && !wlasna) noweZobowiazania.Add(id);
                }
            }
        }

        if (root.TryGetProperty("cursor", out var cur))
            Repo.SetSetting(x, KluczKursor, cur.GetInt64().ToString(System.Globalization.CultureInfo.InvariantCulture));

        // zobowiązania z innego urządzenia: uzupełnij ich płatności w miesiącach wygenerowanych tutaj
        Repo.GenerateFor(x, noweZobowiazania);
        noweLokalne = Convert.ToInt64(x.Scalar("SELECT " + string.Join(" + ",
            Tabele.Select(t => $"(SELECT COUNT(*) FROM {t.Nazwa} WHERE DoWyslania=1)")))) > 0;

        x.Commit();
        return widoczne;
    }

    private static object ToDb(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.Null or JsonValueKind.Undefined => DBNull.Value,
        JsonValueKind.Number => v.GetInt64(),
        JsonValueKind.True => 1L,
        JsonValueKind.False => 0L,
        _ => v.GetString() ?? (object)DBNull.Value
    };

    private void SetStatus(SyncState s, string text)
    {
        State = s;
        StatusText = text;
        StatusChanged?.Invoke();
    }

    private static string Skroc(string s) => s.Length > 200 ? s[..200] + "…" : s;

    // ------------------------------------------------------------ tabele

    private sealed record Tabela(string Nazwa, string Json, string[] Kolumny)
    {
        public int IndeksZmieniono => Array.IndexOf(Kolumny, "Zmieniono");
    }

    /// <summary>Kolejność ma znaczenie: najpierw dzieci, potem zobowiązania, płatności, na końcu operacje z wyciągów.</summary>
    private static readonly Tabela[] Tabele =
    {
        new("Dzieci", "dzieci", new[] { "Id", "Imie", "Zmieniono", "Usuniete" }),
        new("Zobowiazania", "zobowiazania", new[]
        {
            "Id", "Nazwa", "Kategoria", "KwotaGr", "DzienPlatnosci", "CoIleMiesiecy", "DataStartu", "DataKonca",
            "Odbiorca", "NrKonta", "DzieckoId", "Miejsce", "Harmonogram", "Aktywne", "Uwagi", "Zmieniono", "Usuniete"
        }),
        new("Platnosci", "platnosci", new[]
        {
            "Id", "ZobowiazanieId", "Rok", "Miesiac", "Termin", "KwotaGr", "Oplacone", "DataZaplaty", "Uwagi",
            "Auto", "Zmieniono", "Usuniete"
        }),
        new("Operacje", "operacje", new[]
        {
            "Id", "Bank", "Rachunek", "DataOperacji", "DataKsiegowania", "Rodzaj", "KwotaGr", "Kontrahent", "NrKonta",
            "Tytul", "Kategoria", "PlatnoscId", "Zmieniono", "Usuniete"
        }),
    };
}
