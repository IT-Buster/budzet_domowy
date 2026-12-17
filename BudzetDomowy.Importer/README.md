# Importer wyciągów (budzet-importer)

Usługa w tle, która sama zasila Budżet domowy operacjami z wyciągów bankowych.

**Co robi:** co godzinę (`INTERWAL_MINUT`):
1. synchronizuje się z serwerem budzet.bekapeka.org (jak każde urządzenie – ma własną lokalną kopię bazy),
2. sprawdza pliki CSV w folderze **Wyciagi** na Dysku Google oraz w Gmailu z ostatnich `GMAIL_DNI` dni: załączniki CSV, wyciągi PDF z VeloBanku (w ZIP-ie z hasłem) i dzienne powiadomienia z mBanku (.htm) – szczegóły niżej,
3. nowe pliki wczytuje tym samym kodem co aplikacja (VeloBank, mBank), dodaje nowe operacje, oznacza płatności tylko przy **pewnym** dopasowaniu,
4. wysyła zmiany na serwer – po chwili widać je w aplikacjach na komputerze i telefonie.

Pliki przetworzone zapamiętuje (Dysk: po sumie MD5 pliku, więc poprawiony plik wczyta ponownie; Gmail: po id wiadomości). Operacje już wczytane (np. ręcznie) nie dublują się. Pliki, które nie są wyciągiem (np. zestawienia PayU), pomija.
Wszystko tylko **czyta**: nie usuwa plików z Dysku, nie zmienia ani nie oznacza maili.

## Wyciągi z poczty

| Bank | Mail | Załącznik | Jakość danych |
|---|---|---|---|
| VeloBank | „Wyciąg bankowy” (codziennie, miesięczny po zmianie okresu) od `velobank.pl` | `.zip` zabezpieczony hasłem, w środku PDF-y | pełne: numery kont, kontrahent, tytuł, saldo |
| mBank | „mBank – powiadomienie e-mail” (codziennie) od `mbank.pl` | `.htm` | uboższe: ucięte nazwy, maskowane numery kont, brak salda |

- **VeloBank:** hasło to „Hasło do odszyfrowania dokumentów” z bankowości. Plik z hasłem (po jednym w linii, nowsze na górze – bank trzyma archiwum haseł) jest montowany jako `/run/secrets/velobank_zip` (zmienna `VELOBANK_ZIP_HASLO_PLIK` w `.env`). Tekst z PDF-a czyta `pdftotext` (poppler, w obrazie). Wyciąg jest przyjmowany tylko, gdy suma operacji zgadza się z saldem początkowym i końcowym. Bez hasła albo z nieprawidłowym plik **nie** jest oznaczany jako przetworzony – wczyta się po poprawieniu hasła. W ZIP-ie bywa kilka PDF-ów: wczytywane są tylko rachunki PLN, z których są już operacje w bazie (konta walutowe i oszczędnościowe pomijane).
- **mBank:** powiadomienie wczytuje tylko przelewy z rachunków, z których są już operacje w bazie, i tylko za okres po ostatnim pełnym wyciągu CSV. Autoryzacje i doładowania kart są pomijane (karta wchodzi z CSV po zaksięgowaniu). Takie operacje mają Id `pw-…`; gdy przyjdzie CSV z tego dnia, **zastępuje** je (powiązanie z płatnością zostaje). Płatności oznaczane są z nich tylko przy pewnym dopasowaniu, czyli w praktyce po kwocie i nazwie.
- **CSV zapisany przez arkusz:** plik z mBanku otwarty i zapisany ponownie w arkuszu (każdy wiersz w jednym polu w cudzysłowie, polskie znaki jako `£`, `Ê`, `Œ`) jest rozpoznawany i naprawiany; plik mBanku bez żadnej operacji kończy się błędem, a nie cichym „0 operacji”.
- **PDF z Dysku:** wyciągi PDF wrzucone do folderu Wyciagi są pomijane (czytane są tylko CSV z Dysku).
- **Duplikaty:** ta sama operacja z kilku źródeł (CSV, PDF, powiadomienie) ma różny tekst, więc oprócz Id porównywane są bank, rachunek, data i kwota: dodawana jest tylko nadwyżka ponad to, co już jest w bazie.

## Gdzie działa

- HP 630, kontener `budzet-importer`, kod w `~/budzet-importer` (kopia repozytorium), compose w `~/budzet-importer/BudzetDomowy.Importer/`.
- Brak portów (niczego nie wystawia). Sieć 172.30.8.0/24. Baza importera w wolumenie Dockera `budzetdomowyimporter_dane`.
- Dysk: konto usługi Google `wyciagi@evident-galaxy-434907-v4.iam.gserviceaccount.com`, któremu folder Wyciagi jest udostępniony do odczytu. Klucz JSON leży na serwerze w `~/`, montowany tylko do odczytu.
- Gmail: IMAP z hasłem aplikacji Google (to samo co monitoring HP 630), skrzynka otwierana tylko do odczytu.
- Hasło do ZIP-ów VeloBanku: plik `~/secrets/velobank-zip.haslo` (katalog 700), montowany tylko do odczytu.
- Sekrety w `~/budzet-importer/BudzetDomowy.Importer/.env` (chmod 600) – wzór w `.env.example`.

## Wdrożenie / aktualizacja

Z katalogu głównego repozytorium na len40:

```bash
git ls-files -co --exclude-standard -z | tar --null -T - -czf - | ssh hp630 "tar -xzf - -C ~/budzet-importer"
ssh hp630 "cd ~/budzet-importer/BudzetDomowy.Importer && docker compose up -d --build"
```

Podgląd: `ssh hp630 docker logs --tail 50 budzet-importer`.
Jedno przejście na próbę: `docker compose run --rm -e JEDEN_RAZ=1 budzet-importer`.
