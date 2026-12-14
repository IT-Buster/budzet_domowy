<#
.SYNOPSIS
  Buduje instalatory Budżetu domowego i (opcjonalnie) publikuje wydanie na GitHubie.

.DESCRIPTION
  Samoaktualizacja w aplikacjach szuka w najnowszym wydaniu repozytorium IT-Buster/budzet_domowy plików:
    BudzetDomowy-X.Y.Z-windows.exe   (jeden plik, bez instalowania .NET)
    BudzetDomowy-X.Y.Z.apk
  Ten skrypt tworzy je w katalogu publish\wydanie. Z przełącznikiem -Opublikuj zakłada też wydanie vX.Y.Z
  na GitHubie (GitHub sam liczy sumy SHA-256, które aplikacje sprawdzają po pobraniu).

  APK musi być podpisany TYM SAMYM kluczem co poprzednie wersje, inaczej Android nie zainstaluje aktualizacji.
  Dotąd jest to klucz debug z len40: %LOCALAPPDATA%\Xamarin\Mono for Android\debug.keystore – trzymaj jego kopię.

.EXAMPLE
  .\tools\wydanie.ps1
  .\tools\wydanie.ps1 -Opublikuj -Opis .\opis-wydania.md
#>
param(
    [switch]$Opublikuj,
    [string]$Opis
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
Set-Location $root

# --- wersja musi być taka sama we wszystkich miejscach
[xml]$win = Get-Content BudzetDomowy\BudzetDomowy.csproj
[xml]$mob = Get-Content BudzetDomowy.Mobile\BudzetDomowy.Mobile.csproj
$wersja = ($win.Project.PropertyGroup | Where-Object { $_.Version } | Select-Object -First 1).Version
$wersjaMob = ($mob.Project.PropertyGroup | Where-Object { $_.ApplicationDisplayVersion } | Select-Object -First 1).ApplicationDisplayVersion
$wersjaSrv = (Get-Content server\package.json -Raw | ConvertFrom-Json).version
if ($wersja -ne $wersjaMob -or $wersja -ne $wersjaSrv) {
    throw "Różne wersje: Windows $wersja, Android $wersjaMob, serwer $wersjaSrv. Popraw przed wydaniem."
}
Write-Host "Wersja $wersja" -ForegroundColor Green

if ($Opublikuj) {
    if (git status --porcelain) { throw 'Są niezacommitowane zmiany – wydanie musi powstać z czystego stanu.' }
    if ((git branch --show-current) -ne 'main') { throw 'Wydanie publikuje się z gałęzi main (po scaleniu pull requesta).' }
    if (-not $Opis -or -not (Test-Path $Opis)) { throw 'Podaj -Opis <plik.md> z listą zmian (pokaże się w oknie aktualizacji).' }
    $login = gh api user --jq .login
    if ($login -ne 'IT-Buster') { throw "Aktywne konto gh to $login. Przełącz: gh auth switch -u IT-Buster" }
}

$out = Join-Path $root 'publish\wydanie'
New-Item -ItemType Directory -Force $out | Out-Null

# --- Windows: jeden plik .exe
dotnet publish BudzetDomowy -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -o publish\win
$exe = Join-Path $out "BudzetDomowy-$wersja-windows.exe"
Copy-Item publish\win\BudzetDomowy.exe $exe -Force

# --- Android: APK podpisany kluczem z tego komputera
$java = 'C:\Program Files\Microsoft\jdk-21.0.13.103-hotspot'
$sdk = Join-Path $env:LOCALAPPDATA 'Android\Sdk'
dotnet publish BudzetDomowy.Mobile -f net10.0-android -c Release -o publish\android "-p:JavaSdkDirectory=$java" "-p:AndroidSdkDirectory=$sdk"
$apk = Join-Path $out "BudzetDomowy-$wersja.apk"
Copy-Item publish\android\pl.waw.bk.budzet-Signed.apk $apk -Force

Get-FileHash $exe, $apk -Algorithm SHA256 | Format-Table Hash, Path -AutoSize

if ($Opublikuj) {
    git tag -l "v$wersja" | ForEach-Object { Write-Host "Tag v$wersja już istnieje – wydanie zostanie do niego dołączone." }
    gh release create "v$wersja" $exe $apk -R IT-Buster/budzet_domowy --title "Budżet domowy $wersja" --notes-file $Opis
    Write-Host "Opublikowano. Aplikacje zaproponują aktualizację przy najbliższym sprawdzeniu (raz na dobę albo z menu)." -ForegroundColor Green
} else {
    Write-Host "Zbudowano w $out. Żeby opublikować: .\tools\wydanie.ps1 -Opublikuj -Opis <plik.md>" -ForegroundColor Yellow
}
