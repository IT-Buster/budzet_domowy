using System.Security.Cryptography;
using BudzetDomowy.Bank;
using BudzetDomowy.Data;
using BudzetDomowy.Importer;
using BudzetDomowy.Sync;

// Ustawienia z otoczenia (docker-compose / plik .env):
//   SYNC_URL, SYNC_KLUCZ        – serwer budżetu i klucz dostępu (ten sam co w aplikacjach)
//   BAZA                        – lokalna baza importera (domyślnie /data/budzet.db)
//   INTERWAL_MINUT              – co ile minut sprawdzać (domyślnie 60)
//   DRIVE_KLUCZ, DRIVE_FOLDER   – plik JSON konta usługi Google i id folderu „Wyciagi” (Dysk wyłączony, gdy brak)
//   GMAIL_LOGIN, GMAIL_HASLO_APLIKACJI, GMAIL_DNI – poczta przez IMAP (tylko odczyt; wyłączona, gdy brak hasła)
//   GMAIL_FOLDERY               – foldery/etykiety IMAP do przeszukania, po przecinku (domyślnie „Wszystkie”, a gdy go brak – INBOX);
//                                 np. "INBOX,Załącznik", gdy filtr przenosi powiadomienia banku do etykiety poza Odebranymi
//   VELOBANK_ZIP_HASLA          – plik z hasłem(ami) do ZIP-ów z wyciągami VeloBanku, po jednym w linii (domyślnie /run/secrets/velobank_zip)
//   JEDEN_RAZ=1                 – jedno przejście i koniec (do testów)
Console.OutputEncoding = System.Text.Encoding.UTF8;
string Env(string k, string d = "") => Environment.GetEnvironmentVariable(k) is { Length: > 0 } v ? v : d;
void Log(string s) => Console.WriteLine($"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {s}");

string wersja = typeof(Zrodlo).Assembly.GetName().Version?.ToString(3) ?? "?";
Database.Initialize(Env("BAZA", "/data/budzet.db"));
var sync = SyncService.Instance;
if (Env("SYNC_URL").Length == 0 || Env("SYNC_KLUCZ").Length == 0) { Log("Brak SYNC_URL / SYNC_KLUCZ – koniec."); return 1; }
if (sync.Url != Env("SYNC_URL").TrimEnd('/') || sync.Klucz != Env("SYNC_KLUCZ")) sync.Configure(Env("SYNC_URL"), Env("SYNC_KLUCZ"));

var zrodla = new List<Zrodlo>();
if (Env("DRIVE_KLUCZ").Length > 0 && File.Exists(Env("DRIVE_KLUCZ")) && Env("DRIVE_FOLDER").Length > 0)
    zrodla.Add(new ZrodloDysk(Env("DRIVE_KLUCZ"), Env("DRIVE_FOLDER")));
if (Env("GMAIL_HASLO_APLIKACJI").Length > 0 && Env("GMAIL_LOGIN").Length > 0)
    zrodla.Add(new ZrodloGmail(Env("GMAIL_LOGIN"), Env("GMAIL_HASLO_APLIKACJI"), int.Parse(Env("GMAIL_DNI", "60")),
        Env("GMAIL_FOLDERY").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)));
var hasla = WczytajHasla(Env("VELOBANK_ZIP_HASLA", "/run/secrets/velobank_zip"));
Log($"Importer wyciągów {wersja}. Źródła: {(zrodla.Count == 0 ? "brak" : string.Join(", ", zrodla.Select(z => z.Nazwa)))}. Hasła do ZIP-ów VeloBanku: {hasla.Count}");

var interwal = TimeSpan.FromMinutes(double.Parse(Env("INTERWAL_MINUT", "60"), System.Globalization.CultureInfo.InvariantCulture));
// Przejście co INTERWAL_MINUT, a także na żądanie z aplikacji („Sprawdź pocztę i wyciągi teraz”):
// co pół minuty pytamy serwer budżetu, czy ktoś zlecił sprawdzenie (przy okazji serwer wie, że importer działa).
var nastepne = DateTime.UtcNow;
long obsluzone = 0;
while (true)
{
    bool naZadanie = false;
    try
    {
        var stan = await ImportZdalny.StanAsync(jakoImporter: true);
        if (obsluzone == 0) obsluzone = stan.Zakonczono;               // stare zlecenia sprzed startu już obsłużone
        naZadanie = stan.Zlecono > stan.Zakonczono && stan.Zlecono > obsluzone;
        if (naZadanie) { obsluzone = stan.Zlecono; Log("Zlecenie z aplikacji: sprawdzam teraz"); }
    }
    catch (Exception e) when (e is HttpRequestException or TaskCanceledException or InvalidOperationException)
    { /* serwer chwilowo niedostępny – spróbujemy za pół minuty */ }

    if (naZadanie || DateTime.UtcNow >= nastepne)
    {
        string wynik;
        try { wynik = await Przejscie(); }
        catch (Exception e) { wynik = "Błąd importu: " + e.Message; Log("BŁĄD: " + e.Message); }
        nastepne = DateTime.UtcNow + interwal;
        try { await ImportZdalny.ZapiszWynikAsync($"{DateTime.Now:HH:mm} {wynik}"); }
        catch (Exception e) { Log("Nie udało się zapisać wyniku na serwerze: " + e.Message); }
        if (Env("JEDEN_RAZ") == "1") break;
    }
    await Task.Delay(TimeSpan.FromSeconds(30));
}
return 0;

/// <summary>Jedno przejście: Dysk + Gmail + wykrywanie zapłaconych. Zwraca krótki opis wyniku (dla aplikacji).</summary>
async Task<string> Przejscie()
{
    // najpierw pobierz zmiany z innych urządzeń (płatności, wcześniej wczytane operacje)
    if (!await sync.SyncNowAsync()) { Log("Synchronizacja nieudana: " + sync.StatusText); return "Synchronizacja z serwerem nieudana: " + sync.StatusText; }
    var nowePliki = new List<string>();

    int pliki = 0, dodane = 0, oplacone = 0;
    foreach (var z in zrodla)
    {
        List<Plik> lista;
        try { lista = await z.ListaAsync(); }
        catch (Exception e) { Log($"{z.Nazwa}: nie udało się odczytać listy – {e.Message}"); continue; }

        foreach (var p in lista)
        {
            string klucz = $"Importer.{z.Nazwa}.{p.Id}";
            if (Repo.GetSetting(klucz) == p.Wersja) continue;      // już przetworzony
            try
            {
                byte[] dane = await z.PobierzAsync(p);
                string skrot = Convert.ToHexString(SHA256.HashData(dane))[..16];
                Zalaczniki.Wynik wczytane;
                try
                {
                    var znane = RepoOperacje.RachunkiBanku("VeloBank").ToHashSet();
                    var mbank = RepoOperacje.RachunkiBanku("mBank");
                    var mbankWlasne = RepoOperacje.RachunkiWlasneBanku("mBank");
                    wczytane = Zalaczniki.Wczytaj(p.Nazwa, dane, hasla,
                        koncowka => koncowka.Length >= 6 ? mbank.FirstOrDefault(r => r.EndsWith(koncowka, StringComparison.Ordinal)) : null,
                        koncowka => koncowka.Length >= 6 ? mbankWlasne.FirstOrDefault(r => r.EndsWith(koncowka, StringComparison.Ordinal)) : null, znane);
                }
                catch (Exception e) when (e is BrakHaslaException or BladSrodowiskaException or InvalidDataException)
                {
                    // brak po naszej stronie (hasło, program) albo wyciąg nie przeszedł kontroli sald (błędnie odczytany) –
                    // nie oznaczamy pliku, żeby po poprawce został wczytany; w logu widać, że coś jest nie tak
                    Log($"{z.Nazwa}: {p.Nazwa} – {e.Message}; spróbuję ponownie");
                    continue;
                }
                catch (Exception e)
                {
                    Log($"{z.Nazwa}: {p.Nazwa} – to nie jest znany wyciąg ({e.Message}), pomijam");
                    Repo.SetSetting(klucz, p.Wersja);
                    continue;
                }
                foreach (var uwaga in wczytane.Uwagi) Log($"{z.Nazwa}: {p.Nazwa} – {uwaga}");

                foreach (var w in wczytane.Wyciagi)
                {
                    var (nowe, propozycje) = RepoOperacje.Przygotuj(w);
                    // bez człowieka zatwierdzamy tylko pewne dopasowania (numer konta albo kwota + nazwa)
                    foreach (var pr in propozycje) pr.Zatwierdzona = pr.Pewna;
                    var r = RepoOperacje.Importuj(nowe, propozycje);
                    dodane += r.Dodane; oplacone += r.Oplacone;
                    nowePliki.Add($"{w.Bank} (+{r.Dodane})");
                    Log($"{z.Nazwa}: {p.Nazwa} [{skrot}] {w.Bank}{(w.Slaby ? " (powiadomienie)" : "")} …{w.Rachunek[^4..]}: operacji {w.Operacje.Count}, nowych {r.Dodane}, opłaconych płatności {r.Oplacone}"
                        + (propozycje.Count(pr => !pr.Pewna) is > 0 and var n ? $", niepewnych dopasowań {n} (do zatwierdzenia w programie)" : ""));
                }
                Repo.SetSetting(klucz, p.Wersja);
                pliki++;
            }
            catch (Exception e) { Log($"{z.Nazwa}: {p.Nazwa} – błąd: {e.Message}"); }
        }
    }

    // płatności, które pojawiły się później niż przelew (np. nowy rachunek) – tylko pewne dopasowania
    var zaplacone = RepoOperacje.ZnajdzZaplacone().Where(p => p.Pewna).ToList();
    if (zaplacone.Count > 0)
    {
        oplacone += RepoOperacje.ZapiszZaplacone(zaplacone);
        foreach (var p in zaplacone)
            Log($"Opłacono z wyciągu: {p.Platnosc.Nazwa} {p.Platnosc.Termin:dd.MM.yyyy} ← {p.Operacja.DataOperacji:dd.MM} {p.Operacja.Kwota:N2}");
    }

    if (dodane > 0 || oplacone > 0)
    {
        bool ok = await sync.SyncNowAsync();
        Log($"Przetworzono plików {pliki}: nowych operacji {dodane}, opłaconych płatności {oplacone}. Wysyłka: {sync.StatusText}");
    }
    string zrodlaTekst = zrodla.Count == 0 ? "(brak skonfigurowanych źródeł)" : string.Join(" i ", zrodla.Select(z => z.Nazwa == "Dysk" ? "Dysk (Wyciagi)" : "Gmail"));
    return pliki == 0 && oplacone == 0
        ? $"Sprawdzono {zrodlaTekst} – brak nowych wyciągów."
        : $"Nowe wyciągi: {(pliki == 0 ? "brak" : string.Join(", ", nowePliki))}; nowych operacji {dodane}, opłaconych płatności {oplacone}.";
}

/// <summary>Hasła do ZIP-ów po jednym w linii (nowsze na górze). Brak pliku = brak haseł. Hasła nie trafiają do logów.</summary>
static List<string> WczytajHasla(string plik) =>
    File.Exists(plik) ? File.ReadAllLines(plik).Select(l => l.Trim()).Where(l => l.Length > 0).ToList() : new List<string>();
