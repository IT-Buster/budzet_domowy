namespace BudzetDomowy.Mobile;

/// <summary>
/// Samoaktualizacja na Androidzie: sprawdza wydanie na GitHubie, pobiera APK (z kontrolą SHA-256)
/// i otwiera systemowy instalator. Android zawsze pyta użytkownika o zgodę – tego nie da się (i nie należy) obejść.
/// Aktualizacja zainstaluje się tylko, jeśli nowy APK jest podpisany tym samym kluczem co zainstalowany.
/// </summary>
public static class Aktualizator
{
    public static Version Obecna =>
        Aktualizacje.Normalizuj(Version.TryParse(AppInfo.Current.VersionString, out var v) ? v : new Version(0, 0, 0));

    private static int _sprawdzanie;

    /// <summary>
    /// Przy uruchomieniu (zawsze) i przy powrocie do aplikacji (najwyżej co <paramref name="minOdstep"/>):
    /// pytanie tylko wtedy, gdy jest nowsza wersja. Jedno okno naraz, nawet gdy start i wznowienie zbiegną się w czasie.
    /// </summary>
    public static async Task SprawdzPrzyStarcieAsync(TimeSpan? minOdstep = null)
    {
        if (Interlocked.Exchange(ref _sprawdzanie, 1) == 1) return;
        try
        {
            var w = await Aktualizacje.SprawdzAutomatycznieAsync(Obecna, minOdstep);
            if (w?.Android is null) return;
            await MainThread.InvokeOnMainThreadAsync(() => ZapytajAsync(w));
        }
        catch { /* sprawdzenie aktualizacji nigdy nie blokuje aplikacji */ }
        finally { Interlocked.Exchange(ref _sprawdzanie, 0); }
    }

    /// <summary>Przycisk „Sprawdź aktualizacje” w zakładce Więcej.</summary>
    public static async Task SprawdzRecznieAsync()
    {
        var w = await Aktualizacje.NajnowszeAsync();
        var page = Shell.Current;
        if (w is null)
            await page.DisplayAlertAsync("Aktualizacje", "Nie udało się sprawdzić (brak internetu albo brak wydań).", "OK");
        else if (w.Wersja <= Obecna || w.Android is null)
            await page.DisplayAlertAsync("Aktualizacje", $"Masz najnowszą wersję ({Obecna}).", "OK");
        else
            await ZapytajAsync(w);
    }

    private static async Task ZapytajAsync(Wydanie w)
    {
        var page = Shell.Current;
        string opis = w.Opis.Length > 600 ? w.Opis[..600] + "…" : w.Opis;
        string a = await page.DisplayActionSheetAsync(
            $"Nowa wersja {w.Wersja} (masz {Obecna}). {opis}", "Później", null, "Zaktualizuj teraz", "Pomiń tę wersję");
        if (a == "Pomiń tę wersję") Aktualizacje.Pomin(w);
        else if (a == "Zaktualizuj teraz") await AktualizujAsync(w);
    }

    private static async Task AktualizujAsync(Wydanie w)
    {
        var page = Shell.Current;
#if ANDROID
        if (!Platforms.Android.InstalatorApk.MoznaInstalowac())
        {
            await page.DisplayAlertAsync("Pozwolenie na instalację",
                "Android poprosi teraz o zgodę na instalowanie aplikacji z Budżetu domowego. Włącz ją, wróć tutaj i jeszcze raz wybierz „Zaktualizuj teraz”.", "OK");
            Platforms.Android.InstalatorApk.OtworzUstawienia();
            return;
        }
#endif
        var bar = new ProgressBar { ProgressColor = Theme.Primary };
        var lbl = new Label { Text = $"Pobieranie wersji {w.Wersja}…", HorizontalTextAlignment = TextAlignment.Center };
        var okno = new ContentPage
        {
            BackgroundColor = Theme.Tlo,
            Content = new VerticalStackLayout { Padding = 30, Spacing = 16, VerticalOptions = LayoutOptions.Center, Children = { lbl, bar } }
        };
        await page.Navigation.PushModalAsync(okno);
        try
        {
            string apk = Path.Combine(FileSystem.CacheDirectory, $"BudzetDomowy-{w.Wersja}.apk");
            await Aktualizacje.PobierzAsync(w.Android!, apk, new Progress<double>(v => bar.Progress = v));
            await page.Navigation.PopModalAsync();
            await Launcher.Default.OpenAsync(new OpenFileRequest("Aktualizacja Budżetu domowego",
                new ReadOnlyFile(apk, "application/vnd.android.package-archive")));
        }
        catch (Exception ex)
        {
            if (page.Navigation.ModalStack.Count > 0) await page.Navigation.PopModalAsync();
            await page.DisplayAlertAsync("Aktualizacja nie powiodła się", ex.Message, "OK");
        }
    }
}
