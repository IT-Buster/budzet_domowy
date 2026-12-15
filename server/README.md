# Serwer synchronizacji (Cloudflare Worker + D1)

Mały serwer, przez który aplikacja Windows i aplikacja na Androida wymieniają dane. Każde urządzenie ma pełną kopię danych u siebie i działa bez internetu. Serwer przechowuje wspólną wersję danych i rozstrzyga konflikty.

- `src/index.ts`: cały serwer, czyli jeden endpoint `POST /api/sync` i `GET /api/health`
- `schema.sql`: tabele w bazie D1 (te same co w aplikacjach plus kolumna `Wersja`)
- `wrangler.jsonc`: konfiguracja Workera

## Pierwsze wdrożenie

Potrzebne jest darmowe konto Cloudflare. Plan Workers Free z D1 w zupełności wystarczy dla jednej rodziny.

```powershell
cd server
npm install
npx wrangler login
```

`wrangler login` otwiera przeglądarkę, w której trzeba zalogować się do Cloudflare i zezwolić na dostęp.

```powershell
npx wrangler d1 create budzet
```

To polecenie wypisze `database_id`. Wklej go do `wrangler.jsonc` w miejsce zer.

```powershell
npm run db:init
npx wrangler secret put API_KEY
npm run deploy
```

Przy `secret put` wpisz klucz dostępu, czyli długi losowy ciąg znaków. Ten sam klucz wpiszesz potem w obu aplikacjach. Klucz można wygenerować tak:

```powershell
-join ((48..57)+(97..122) | Get-Random -Count 40 | ForEach-Object {[char]$_})
```

Po `deploy` wrangler poda adres w rodzaju `https://budzet-domowy.<twoje-konto>.workers.dev`. Ten adres wpisz w aplikacjach (menu „Synchronizacja” na Windows, zakładka „Więcej” na telefonie).

## Aktualizacja serwera do 0.2.0 (wyciągi bankowe)

Wersja 0.2.0 synchronizuje też operacje z wyciągów (tabela `Operacje`). Na istniejącym serwerze wystarczy dołożyć tabelę i wdrożyć nowy kod. `schema.sql` używa `CREATE TABLE IF NOT EXISTS`, więc ponowne uruchomienie nie rusza istniejących danych:

```powershell
npm run db:init
npm run deploy
```

Aplikacje 0.1.x działają z nowym serwerem jak dotąd (nie wysyłają operacji i ignorują je w odpowiedzi). Aplikacja 0.2.0 ze starym serwerem też działa, ale operacje zostaną tylko na urządzeniu, na którym je zaimportowano.

## Aktualizacja serwera do 0.7.0 (import na żądanie)

Dochodzi tabela `Importer` (zlecenia „Sprawdź pocztę i wyciągi teraz” dla importera na HP 630) i adresy `/api/import`, `/api/import/wynik`. Tak samo jak wyżej:

```powershell
npx wrangler d1 execute budzet --remote --file schema.sql
npx wrangler deploy
```

Starsze aplikacje działają bez zmian. Importer 0.7.0 ze starym serwerem dalej importuje co godzinę, tylko przycisk w aplikacjach zgłosi, że serwer nie obsługuje importu na żądanie.

## Własna domena: budzet.bekapeka.org

Serwer działa pod adresem `https://budzet.bekapeka.org`, ustawionym w `routes` w `wrangler.jsonc`. Domena `bekapeka.org` jest w Cloudflare, więc `npm run deploy` sam zakłada rekord DNS dla `budzet` i certyfikat HTTPS. Pozostałe rekordy domeny zostają bez zmian. Jeśli rekord `budzet` już istnieje, wdrożenie zgłosi konflikt i trzeba go najpierw usunąć.

Domena `bk.waw.pl` zostaje w ClouDNS (obsługuje tam pocztę) i nie jest potrzebna serwerowi. Gdyby kiedyś miała być przeniesiona do Cloudflare, najpierw trzeba ustawić i przetestować przekierowanie poczty w Cloudflare (Email Routing), a dopiero potem zmieniać serwery DNS u rejestratora.

## Uruchomienie lokalne (testy)

```powershell
npm run db:init:local
npm run dev
```

Klucz do testów lokalnych ustawia się w pliku `.dev.vars` (`API_KEY=...`), który nie trafia do gita. Serwer działa wtedy pod `http://127.0.0.1:8787`. W emulatorze Androida ten sam serwer jest dostępny pod `http://10.0.2.2:8787`.

## Jak działa synchronizacja

- Każdy wiersz ma czas zmiany (`Zmieniono`) i znacznik usunięcia (`Usuniete`). Usunięcie tylko oznacza wiersz, żeby informacja o nim dotarła na inne urządzenia.
- Aplikacja wysyła wiersze zmienione lokalnie i dostaje wszystko, co na serwerze ma `Wersja` większą niż jej kursor.
- Przy konflikcie wygrywa późniejsza zmiana. Wyjątki dla płatności: płatność wygenerowana automatycznie nigdy nie nadpisze opłaconej, a ręczne oznaczenie „opłacone” wygrywa z automatyczną, nawet nowszą.
- Płatność ma stały identyfikator `{zobowiązanie}:{rrrr-mm}`, więc gdy telefon i komputer niezależnie wygenerują ten sam miesiąc, nie powstanie duplikat.
- Klucz dostępu jest sprawdzany przy każdym zapytaniu (nagłówek `Authorization: Bearer ...`).
