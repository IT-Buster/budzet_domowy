# Budżet domowy

Aplikacja do pilnowania stałych opłat w domu: rachunków za media, czynszu, rat, ubezpieczeń, abonamentów oraz opłat za zajęcia dzieci. Działa na **Windows** (WinForms) i na **Androidzie** (.NET MAUI, plik APK). Obie wersje mają wspólne dane, synchronizowane przez mały serwer w Cloudflare.

Każde urządzenie trzyma pełną kopię danych w lokalnej bazie SQLite, więc wszystko działa także bez internetu. Zmiany wymieniane są z serwerem zaraz po zapisie, co 2 minuty i przy uruchomieniu, a na telefonie także po powrocie do aplikacji.

Najważniejsze, co robi: na każdy miesiąc sama tworzy listę płatności do zrobienia, pokazuje co jest opłacone, co się zbliża, a co jest po terminie.

![Płatności miesiąca](docs/screenshots/01_platnosci_miesiaca.png)

## Jak to działa

1. **Wpisujesz stałe opłaty raz:** nazwę, kwotę, jak często się powtarzają (co miesiąc, co 2 miesiące, kwartalnie, co pół roku, raz w roku albo jednorazowo), dzień płatności, odbiorcę i numer konta. Możesz też podać datę ostatniej płatności, np. koniec kredytu albo koniec roku szkolnego.
2. **Program sam tworzy płatności** na bieżący i następny miesiąc. Jeśli przez jakiś czas go nie uruchomisz, przy następnym starcie uzupełni wszystkie pominięte miesiące, więc żaden rachunek nie umknie. Przeglądanie przyszłych miesięcy tworzy płatności na zapas, więc łatwo zaplanować wydatki.
3. **Odznaczasz, co zostało zapłacone.** Przy rachunkach o zmiennej kwocie (prąd, gaz, woda) w zobowiązaniu wpisujesz kwotę szacunkową, a przy opłacaniu poprawiasz ją na faktyczną z faktury.
4. **Przy każdym uruchomieniu** program pokazuje przypomnienie z listą płatności po terminie i tych, które trzeba zapłacić w ciągu 3 dni.

Zmiana kwoty lub cyklu zobowiązania przelicza tylko nieopłacone płatności od bieżącego miesiąca. Historia opłaconych pozostaje nietknięta.

## Zakładki

### Płatności miesiąca

**Wykryj zapłacone z wyciągów** (przycisk pod listą, też w Wydatkach i w menu Dane): przeszukuje wczytane wyciągi z ostatnich 4 miesięcy i proponuje oznaczenie nieopłaconych płatności, do których pasuje przelew (pewne dopasowania zaznaczone). Automatyczny importer na HP 630 robi to sam co godzinę dla pewnych dopasowań.

Każdy przycisk ma podpowiedź po najechaniu myszą, a w prawym górnym rogu okna jest krótki opis bieżącej zakładki.

Lista wszystkich płatności w wybranym miesiącu (widoczna na zrzucie wyżej), oznaczona kolorami:

| Kolor | Znaczenie |
|---|---|
| zielony | opłacone |
| czerwony | po terminie (z liczbą dni opóźnienia) |
| żółty | termin dziś lub w ciągu 3 dni |

- Przyciski ◀ / ▶ przełączają miesiące. Opcja „Pokaż wszystkie nieopłacone” zbiera zaległości ze wszystkich miesięcy w jednej liście.
- Podwójne kliknięcie albo spacja otwiera okno opłacania. Jest też cofanie opłacenia, edycja, kopiowanie numeru konta do schowka (do wklejenia w banku) i usunięcie pozycji z jednego miesiąca, np. gdy w wakacje nie ma zajęć.
- Na dole widać sumę za miesiąc, ile już opłacono, ile zostało do zapłaty i łączne zaległości.

![Okno opłacania rachunku](docs/screenshots/05_oplacanie_rachunku.png)

### Rachunki i zobowiązania

Stałe opłaty pogrupowane w kategorie: prąd, gaz, woda, ogrzewanie, czynsz, śmieci, internet/TV/telefon, kredyty, ubezpieczenia, abonamenty, szkoła/przedszkole, podatki i inne. Można też wpisać własną kategorię. Pod listą jest średni koszt miesięczny i roczny, np. opłata roczna jest liczona jako 1/12 na miesiąc.

Zobowiązania, których nie chcesz już opłacać, ale które mają historię płatności, można oznaczyć jako nieaktywne zamiast je usuwać.

- **Lokalizacja** (np. Radzymin Tetmajera, Grudziądz Łąkowa, Grudziądz Narutowicza – albo własna): ustawiasz ją w edycji rachunku. Filtr „Lokalizacja” jest w zakładkach Rachunki i Płatności, a pod listą rachunków widać sumę dla każdej lokalizacji.
- **Cykle:** co miesiąc, co 2 miesiące, kwartalnie, co pół roku, raz w roku, jednorazowo oraz **wybrane miesiące** – np. raty podatku od nieruchomości 15 marca, maja, września i listopada (miesiące „3,5,9,11”).
- Pod listą: suma rachunków płaconych co miesiąc, średni koszt miesięczny (z kwartalnymi, rocznymi itd.) i roczny.

![Rachunki i zobowiązania](docs/screenshots/02_rachunki_i_zobowiazania.png)

### Zajęcia dzieci

Lista dzieci i ich zajęć dodatkowych z harmonogramem („wt i czw 17:00–18:00”), miejscem lub prowadzącym i opłatą: miesięczną, kwartalną albo semestralną. Listę można filtrować po dziecku. Nowe zajęcia domyślnie kończą się 30 czerwca, czyli z końcem roku szkolnego.

![Zajęcia dzieci](docs/screenshots/03_zajecia_dzieci.png)

![Edycja zajęć](docs/screenshots/06_edycja_zajec.png)

### Podsumowanie roczne

Zakładka domyślnie ukryta – włącza się ją w menu **Widok → Zakładka „Podsumowanie roczne”** (ustawienie tylko na danym komputerze). Tabela: miesiące × kategorie albo miesiące × dzieci. Pokazuje kwoty zaplanowane, zapłacone albo pozostałe do zapłaty, z sumami w wierszach i kolumnach.

![Podsumowanie roczne](docs/screenshots/04_podsumowanie_roczne.png)

### Wydatki (wyciągi z banku)

Import historii rachunku w CSV z **VeloBanku** („Historia rachunku …csv”) i **mBanku** („Elektroniczne zestawienie operacji”): przycisk **📥 Importuj wyciąg z banku** w zakładce albo **Dane → Importuj wyciąg z banku**. Można wskazać kilka plików naraz; bank i kodowanie znaków program rozpoznaje sam.

- **Przeglądanie:** kliknięcie kategorii po lewej pokazuje tylko jej operacje, wiersz **Wszystkie** wraca do całej listy. Kliknięcie nagłówka kolumny (Data, Kwota, Opis, Kategoria) sortuje, drugie kliknięcie odwraca kolejność.
- **Szukaj i kwota od–do:** pasek nad listą. Wyszukiwanie po opisie, odbiorcy, tytule i kategorii (kilka słów = wszystkie muszą pasować); kwota liczona bez znaku, więc „od 100 do 500” pokazuje wydatki i wpływy w tym przedziale. Z zaznaczonym **we wszystkich miesiącach** przeszukuje całą historię. Pod listą liczba i suma pokazanych operacji.
- **Wszystkie operacje** (zakupy kartą i BLIK, przelewy, wpływy) trafiają do zakładki z kategorią dobraną automatycznie po nazwie sklepu i rodzaju operacji: spożywcze, jedzenie na mieście, zakupy internetowe, paliwo i transport, subskrypcje itd. Kategorię można zmienić podwójnym kliknięciem (albo dotknięciem na telefonie), także na własną.
- **Opłacanie rachunków:** program sam szuka przelewów pasujących do nieopłaconych płatności z listy rachunków: po numerze konta odbiorcy, kwocie, nazwie i dacie (do 20 dni przed terminem i 35 dni po nim). Przed zapisem pokazuje listę propozycji; pewne są zaznaczone od razu. Zatwierdzona płatność dostaje datę i kwotę z wyciągu. Jeśli przy zobowiązaniu nie było numeru konta, program go zapamiętuje, więc następnym razem dopasowanie jest pewne.
- **Bez dubli:** każda operacja ma identyfikator liczony z jej treści, więc ponowny import tego samego albo nakładającego się pliku dodaje tylko nowe operacje. Operacje jeszcze niezaksięgowane (blokady kartowe) są pomijane i wejdą z następnym wyciągiem.
- **Operacja → rachunek, zajęcia albo płatność** (prawy przycisk na operacji, przyciski pod listą; na telefonie dotknięcie operacji):
  - **Dodaj jako rachunek / zobowiązanie** albo **jako zajęcia dziecka** – otwiera formularz wypełniony z operacji (nazwa odbiorcy lub sklepu, kwota, numer konta, dzień płatności, kategoria zgadnięta po nazwie, np. Fortum → Prąd). Po zapisie ta operacja od razu opłaca płatność ze swojego miesiąca, a kolejne miesiące pojawią się w „Płatnościach” i następne wyciągi opłacą je same.
  - **Przypisz do płatności z listy** – wybór nieopłaconej płatności (najbardziej pasujące na górze); płatność dostaje datę i kwotę z wyciągu.
  - **Odłącz od płatności** – cofa przypisanie, płatność wraca do nieopłaconych.
- **Przelewy własne** (między swoimi kontami) są pokazywane, ale nie liczą się do wydatków ani wpływów. Program rozpoznaje je także wtedy, gdy bank ich tak nie nazywa – np. BLIK na telefon z mBanku do VeloBanku: po numerze konta nadawcy albo po tej samej kwocie, która tego samego lub następnego dnia wpłynęła na drugi własny rachunek.
- Operacje synchronizują się jak reszta danych, więc po imporcie na komputerze widać je też na telefonie (zakładka **Wydatki**).

#### Import automatyczny (HP 630)

Nie trzeba importować ręcznie: wystarczy wrzucić plik CSV z banku do folderu **Wyciagi** na Dysku Google albo wysłać go sobie mailem jako załącznik. Importer czyta też maile od banków: codzienne wyciągi PDF z VeloBanku (ZIP z hasłem) i powiadomienia z mBanku (te ubogie, więc CSV je potem uzupełnia i zastępuje). Usługa `budzet-importer` na serwerze domowym HP 630 co godzinę sprawdza folder i Gmaila, wczytuje nowe pliki i wysyła operacje na serwer. Przelewy opłacające rachunki oznacza tylko przy pewnym dopasowaniu (numer konta albo kwota i nazwa); niepewne zostają do ręcznego oznaczenia. Opis i wdrożenie: [BudzetDomowy.Importer/README.md](BudzetDomowy.Importer/README.md).

**Sprawdź pocztę i wyciągi teraz:** zamiast czekać na cogodzinne przejście – w programie Windows menu **Synchronizacja → Sprawdź pocztę i wyciągi (Dysk) teraz**, na telefonie przycisk w zakładce **Więcej**. Aplikacja zostawia zlecenie na serwerze budżetu, importer (pyta o zlecenia co pół minuty) od razu sprawdza Gmail i folder Wyciagi, a aplikacja po chwili pokazuje wynik i pobiera nowe dane. Działa także z telefonu poza domem.

### Aktualizacje

Program sam sprawdza przy każdym uruchomieniu (od 0.7.1; na Windows także co 6 godzin, gdy jest długo otwarty, a na telefonie przy powrocie do aplikacji, najwyżej co godzinę), czy na GitHubie jest nowsze [wydanie](https://github.com/IT-Buster/budzet_domowy/releases). Ręcznie: **Pomoc → Sprawdź aktualizacje** na Windows, przycisk **Sprawdź aktualizacje** w zakładce **Więcej** na telefonie. Można wybrać „Zaktualizuj teraz”, „Później” albo „Pomiń tę wersję”.

- **Windows:** program pobiera nowy plik `.exe`, sprawdza jego sumę SHA-256 z wydania, podmienia się i uruchamia ponownie. Działa w wersji „jeden plik .exe” z wydania; uruchomiony z kodu źródłowego otwiera tylko stronę wydania. Jeśli program leży w folderze bez prawa zapisu (np. Program Files), też otwiera stronę wydania.
- **Android:** aplikacja pobiera APK, sprawdza sumę SHA-256 i otwiera systemowy instalator. Za pierwszym razem Android poprosi o zgodę na instalowanie aplikacji z Budżetu domowego. Dane zostają, bo aktualizacja nie odinstalowuje aplikacji.
- Wersje 0.1.x nie mają tego mechanizmu, więc wersję 0.2.0 trzeba zainstalować ręcznie, a kolejne przyjdą już same.

Wydanie (instalatory z nazwami, których szukają aplikacje): `.\tools\wydanie.ps1`, a publikacja na GitHubie: `.\tools\wydanie.ps1 -Opublikuj -Opis opis.md`. APK musi być zawsze podpisany tym samym kluczem (obecnie `debug.keystore` z komputera, na którym powstało 0.1.0), inaczej Android odrzuci aktualizację.

### Synchronizacja

- **Windows:** menu **Synchronizacja → Ustawienia serwera**: adres serwera i klucz dostępu. Stan widać na pasku na dole okna (🟢 zsynchronizowano, 🟠 brak internetu, zmiany czekają, 🔴 błąd, np. zły klucz). Kliknięcie paska otwiera ustawienia.
- **Android:** zakładka **Więcej**: ten sam adres i klucz. Stan widać na pasku u góry każdego ekranu. Dotknięcie paska albo pociągnięcie listy w dół synchronizuje od razu.
- Konflikty (ta sama rzecz zmieniona na dwóch urządzeniach bez internetu): wygrywa późniejsza zmiana, a oznaczenie płatności jako opłaconej nigdy nie zostanie cofnięte przez automatycznie przeliczoną płatność.

Jak założyć serwer w Cloudflare: [server/README.md](server/README.md).

### Aplikacja na Androida

Zakładki: **Płatności** (miesiąc, ◀ ▶, „Nieopłacone” w menu u góry, dotknięcie pozycji otwiera opłacanie z poprawą kwoty i kopiowaniem numeru konta), **Rachunki**, **Zajęcia**, **Wydatki** (operacje z wyciągów: sumy wg kategorii z wierszem „Wszystkie”, szukaj, kwota od–do, sortowanie, zmiana kategorii, zamiana w rachunek albo zajęcia), **Więcej** (synchronizacja, dzieci, podsumowanie roczne). Kolory jak w wersji Windows.

### Menu

- **Plik → Utwórz kopię zapasową bazy:** zapisuje kopię pliku bazy w wybranym miejscu.
- **Plik → Otwórz folder z bazą.**
- **Dane → Dzieci:** dodawanie, zmiana imienia i usuwanie dzieci.
- **Dane → Przypomnienia o terminach:** ręcznie wyświetla przypomnienie.
- **Widok → Zakładka „Podsumowanie roczne”:** pokazuje albo ukrywa tę zakładkę.

## Uruchomienie

Wymagany [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
git clone https://github.com/IT-Buster/budzet_domowy.git
cd budzet_domowy
dotnet run --project BudzetDomowy
```

Plik .exe do skopiowania na inny komputer (jeden plik, bez instalowania .NET):

```powershell
dotnet publish BudzetDomowy -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o publish
```

Baza danych tworzy się automatycznie w `Dokumenty\BudzetDomowy\budzet.db`. To zwykły plik SQLite, który można otworzyć np. w [DB Browser for SQLite](https://sqlitebrowser.org/). Baza z wersji 0.0.1 jest przy pierwszym uruchomieniu przenoszona do nowego formatu automatycznie, a obok zostaje jej kopia (`budzet.db.przed-migracja-*.bak`).

### Android (APK)

Potrzebne: moduł .NET dla Androida (`dotnet workload install maui-android`), JDK 21 i Android SDK (np. z Android Studio).

```powershell
dotnet publish BudzetDomowy.Mobile -f net10.0-android -c Release -o publish/android
```

Powstanie plik `publish/android/pl.waw.bk.budzet-Signed.apk`. Skopiuj go na telefon i zainstaluj (Android zapyta o zgodę na instalację z nieznanego źródła). Na telefonie baza jest w prywatnym katalogu aplikacji.

## Budowa projektu

```
BudzetDomowy.Core/          wspólne dla Windows i Androida
├── Models.cs               Dziecko, Zobowiazanie (stała opłata i jej cykl), Platnosc (płatność w danym miesiącu), Operacja (z wyciągu)
├── Slowniki.cs             kategorie, cykle, formatowanie kwot i dat
├── Aktualizacje.cs         najnowsze wydanie z GitHuba, pobieranie z kontrolą SHA-256
├── Bank/
│   ├── Wyciag.cs           wczytywanie CSV z VeloBanku i mBanku (rozpoznanie banku i kodowania)
│   ├── Kategoryzacja.cs    kategoria operacji po nazwie sklepu i rodzaju operacji
│   └── Dopasowanie.cs      które przelewy opłacają które płatności z listy rachunków
├── Data/
│   ├── Database.cs         schemat lokalnej bazy SQLite, migracja z 0.0.1, kopia zapasowa
│   ├── Repo.cs             zapytania i automatyczne tworzenie płatności na kolejne miesiące
│   ├── RepoOperacje.cs     import wyciągu, lista i sumy wydatków, zmiana kategorii
└── Sync/SyncService.cs     synchronizacja z serwerem (w tle, offline-first)

BudzetDomowy.Mobile/        aplikacja na Androida (.NET MAUI)
├── Pages/                  płatności, opłacanie, rachunki/zajęcia, edycja, podsumowanie, ustawienia
└── Platforms/Android/      manifest, aktywność

server/                     Cloudflare Worker + D1 (TypeScript), opis w server/README.md

BudzetDomowy.Importer/      automatyczny import wyciągów z Dysku Google i Gmaila (Docker na HP 630)

BudzetDomowy/               aplikacja Windows (WinForms)
├── Program.cs              start aplikacji, kultura pl-PL, inicjalizacja bazy i synchronizacji
└── Forms/
    ├── MainForm.cs         okno główne, menu, przypomnienie przy starcie
    ├── PaymentsTab.cs      zakładka „Płatności miesiąca”
    ├── ObligationsTab.cs   zakładki „Rachunki i zobowiązania” oraz „Zajęcia dzieci”
    ├── SummaryTab.cs       zakładka „Podsumowanie roczne”
    ├── ExpensesTab.cs      zakładka „Wydatki (wyciągi)”
    ├── ImportForm.cs       import wyciągu i propozycje opłacenia płatności
    ├── UpdateForm.cs       samoaktualizacja (pobranie, podmiana .exe, restart)
    ├── ObligationForm.cs   dodawanie i edycja zobowiązania lub zajęć
    ├── PaymentForm.cs      opłacanie i edycja płatności
    ├── ChildrenForm.cs     lista dzieci
    ├── SyncSettingsForm.cs adres serwera i klucz dostępu
    └── Ui.cs               wspólne elementy interfejsu, kategorie, kolory
```

### Baza danych

| Tabela | Zawartość |
|---|---|
| `Dzieci` | imiona dzieci |
| `Zobowiazania` | stałe opłaty: kwota (w groszach), cykl w miesiącach (0 = jednorazowo), data pierwszej i ostatniej płatności, dzień płatności, odbiorca, nr konta, dziecko, harmonogram i miejsce zajęć |
| `Platnosci` | konkretne płatności: miesiąc, termin, kwota, czy opłacone, data zapłaty. Jedna płatność na zobowiązanie w miesiącu, identyfikator `{zobowiązanie}:{rrrr-mm}` |
| `Operacje` | operacje z wyciągów (od 0.2.0): bank, własny rachunek, data, rodzaj, kwota (ujemna = wydatek), kontrahent, jego nr konta, tytuł, kategoria, opłacona płatność. Identyfikator to skrót treści operacji, więc ponowny import niczego nie dubluje |
| `Ustawienia` | ostatni miesiąc, dla którego wygenerowano płatności, adres serwera, klucz, kursor synchronizacji |

Identyfikatory to GUID-y, więc dwa urządzenia nie nadadzą tego samego numeru. Każda tabela ma też kolumny synchronizacji: `Zmieniono` (czas zmiany), `Usuniete` (usunięcie tylko oznacza wiersz) i `DoWyslania` (zmiana czeka na wysłanie).

Kwoty są zapisywane w groszach jako liczby całkowite, więc nie ma błędów zaokrągleń. Daty mają format `yyyy-MM-dd`.
