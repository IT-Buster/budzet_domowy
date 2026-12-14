# Importer wyciągów (budzet-importer)

Usługa w tle, która sama zasila Budżet domowy operacjami z wyciągów bankowych.

**Co robi:** co godzinę (`INTERWAL_MINUT`):
1. synchronizuje się z serwerem budzet.bekapeka.org (jak każde urządzenie – ma własną lokalną kopię bazy),
2. sprawdza pliki CSV w folderze **Wyciagi** na Dysku Google oraz załączniki CSV w Gmailu z ostatnich `GMAIL_DNI` dni,
3. nowe pliki wczytuje tym samym kodem co aplikacja (VeloBank, mBank), dodaje nowe operacje, oznacza płatności tylko przy **pewnym** dopasowaniu,
4. wysyła zmiany na serwer – po chwili widać je w aplikacjach na komputerze i telefonie.

Pliki przetworzone zapamiętuje (Dysk: po sumie MD5 pliku, więc poprawiony plik wczyta ponownie; Gmail: po id wiadomości). Operacje już wczytane (np. ręcznie) nie dublują się. Pliki, które nie są wyciągiem (np. zestawienia PayU), pomija.
Wszystko tylko **czyta**: nie usuwa plików z Dysku, nie zmienia ani nie oznacza maili. Zaszyfrowanych PDF z banków nie czyta.

## Gdzie działa

- HP 630, kontener `budzet-importer`, kod w `~/budzet-importer` (kopia repozytorium), compose w `~/budzet-importer/BudzetDomowy.Importer/`.
- Brak portów (niczego nie wystawia). Sieć 172.30.8.0/24. Baza importera w wolumenie Dockera `budzetdomowyimporter_dane`.
- Dysk: konto usługi Google `wyciagi@evident-galaxy-434907-v4.iam.gserviceaccount.com`, któremu folder Wyciagi jest udostępniony do odczytu. Klucz JSON leży na serwerze w `~/`, montowany tylko do odczytu.
- Gmail: IMAP z hasłem aplikacji Google (to samo co monitoring HP 630), skrzynka otwierana tylko do odczytu.
- Sekrety w `~/budzet-importer/BudzetDomowy.Importer/.env` (chmod 600) – wzór w `.env.example`.

## Wdrożenie / aktualizacja

Z katalogu głównego repozytorium na len40:

```bash
git ls-files -co --exclude-standard -z | tar --null -T - -czf - | ssh hp630 "tar -xzf - -C ~/budzet-importer"
ssh hp630 "cd ~/budzet-importer/BudzetDomowy.Importer && docker compose up -d --build"
```

Podgląd: `ssh hp630 docker logs --tail 50 budzet-importer`.
Jedno przejście na próbę: `docker compose run --rm -e JEDEN_RAZ=1 budzet-importer`.
