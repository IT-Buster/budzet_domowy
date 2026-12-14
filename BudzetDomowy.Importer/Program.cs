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
    zrodla.Add(new ZrodloGmail(Env("GMAIL_LOGIN"), Env("GMAIL_HASLO_APLIKACJI"), int.Parse(Env("GMAIL_DNI", "60"))));
Log($"Importer wyciągów {wersja}. Źródła: {(zrodla.Count == 0 ? "brak" : string.Join(", ", zrodla.Select(z => z.Nazwa)))}");

var interwal = TimeSpan.FromMinutes(double.Parse(Env("INTERWAL_MINUT", "60"), System.Globalization.CultureInfo.InvariantCulture));
do
{
    try { await Przejscie(); }
    catch (Exception e) { Log("BŁĄD: " + e.Message); }
    if (Env("JEDEN_RAZ") == "1") break;
    await Task.Delay(interwal);
} while (true);
return 0;

async Task Przejscie()
{
    // najpierw pobierz zmiany z innych urządzeń (płatności, wcześniej wczytane operacje)
    if (!await sync.SyncNowAsync()) { Log("Synchronizacja nieudana: " + sync.StatusText); return; }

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
                Wyciag w;
                try { w = Wyciag.Wczytaj(dane); }
                catch (Exception e)
                {
                    Log($"{z.Nazwa}: {p.Nazwa} – to nie jest znany wyciąg CSV ({e.Message}), pomijam");
                    Repo.SetSetting(klucz, p.Wersja);
                    continue;
                }
                var (nowe, propozycje) = RepoOperacje.Przygotuj(w);
                // bez człowieka zatwierdzamy tylko pewne dopasowania (numer konta albo kwota + nazwa)
                foreach (var pr in propozycje) pr.Zatwierdzona = pr.Pewna;
                var r = RepoOperacje.Importuj(nowe, propozycje);
                Repo.SetSetting(klucz, p.Wersja);
                pliki++; dodane += r.Dodane; oplacone += r.Oplacone;
                Log($"{z.Nazwa}: {p.Nazwa} [{skrot}] {w.Bank} …{w.Rachunek[^4..]}: operacji {w.Operacje.Count}, nowych {r.Dodane}, opłaconych płatności {r.Oplacone}"
                    + (propozycje.Count(pr => !pr.Pewna) is > 0 and var n ? $", niepewnych dopasowań {n} (do zatwierdzenia w programie)" : ""));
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
}
