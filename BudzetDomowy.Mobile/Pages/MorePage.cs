using BudzetDomowy.Data;
using BudzetDomowy.Sync;

namespace BudzetDomowy.Mobile.Pages;

/// <summary>Synchronizacja z serwerem, lista dzieci i podsumowanie roczne.</summary>
public class MorePage : ContentPage
{
    private readonly Entry _url, _klucz;
    private readonly Label _status = new() { FontSize = 13, TextColor = Theme.Szary };
    private readonly VerticalStackLayout _dzieci = new() { Spacing = 4 };
    private readonly Entry _noweDziecko = new() { Placeholder = "imię dziecka" };

    public MorePage()
    {
        Title = "Więcej";
        BackgroundColor = Theme.Tlo;
        var sync = SyncService.Instance;

        _url = new Entry { Text = sync.Url, Placeholder = "https://twoj-serwer.workers.dev", Keyboard = Keyboard.Url };
        _klucz = new Entry { Text = sync.Klucz, IsPassword = true, Placeholder = "klucz dostępu" };

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = 16,
                Spacing = 2,
                Children =
                {
                    Header("Synchronizacja"),
                    new Label { FontSize = 13, Text = "Wpisz ten sam adres serwera i klucz co w programie na komputerze. Bez internetu aplikacja działa normalnie, a zmiany wyśle później." },
                    Theme.Caption("Adres serwera"), _url,
                    Theme.Caption("Klucz dostępu"), _klucz,
                    Theme.Btn("Zapisz i synchronizuj", async () =>
                    {
                        sync.Configure(_url.Text ?? "", _klucz.Text ?? "");
                        _url.Text = sync.Url;
                        await sync.SyncNowAsync();
                    }),
                    // importer na serwerze domowym: Gmail + folder „Wyciagi” na Dysku – na żądanie, zamiast czekać godzinę
                    Theme.Btn("Sprawdź pocztę i wyciągi (Dysk) teraz", async () =>
                    {
                        try
                        {
                            string wynik = await ImportZdalny.SprawdzTerazAsync(t => MainThread.BeginInvokeOnMainThread(() => _status.Text = t));
                            await DisplayAlertAsync("Poczta i wyciągi", wynik, "OK");
                        }
                        catch (Exception ex) { await DisplayAlertAsync("Nie udało się", ex.Message, "OK"); }
                    }, primary: false),
                    _status,

                    Header("Podsumowanie roczne"),
                    Theme.Btn("Pokaż podsumowanie", () => Navigation.PushAsync(new SummaryPage()), primary: false),

                    Header("Dzieci"),
                    _dzieci,
                    new Grid
                    {
                        ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) },
                        ColumnSpacing = 8,
                        Children = { _noweDziecko, WithColumn(Theme.Btn("Dodaj", AddChild), 1) }
                    },
                    Header("Aktualizacje"),
                    Theme.Btn("Sprawdź aktualizacje", Aktualizator.SprawdzRecznieAsync, primary: false),
                    new Label { FontSize = 12, TextColor = Theme.Szary, Margin = new Thickness(0, 24, 0, 0),
                        Text = $"Budżet domowy {AppInfo.Current.VersionString} • baza lokalna: {Database.DbPath}" }
                }
            }
        };

        Action onStatus = () => MainThread.BeginInvokeOnMainThread(UpdateStatus);
        Action onData = () => MainThread.BeginInvokeOnMainThread(LoadChildren);
        Loaded += (_, _) => { sync.StatusChanged += onStatus; sync.DataChanged += onData; };
        Unloaded += (_, _) => { sync.StatusChanged -= onStatus; sync.DataChanged -= onData; };
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        UpdateStatus();
        LoadChildren();
    }

    private static Label Header(string t) => new() { Text = t, FontSize = 20, FontAttributes = FontAttributes.Bold, TextColor = Theme.Primary, Margin = new Thickness(0, 18, 0, 6) };

    private static View WithColumn(View v, int col) { Grid.SetColumn(v, col); return v; }

    private void UpdateStatus()
    {
        var s = SyncService.Instance;
        _status.Text = "Stan: " + s.StatusText + (s.Skonfigurowana ? $" • do wysłania: {s.LiczbaDoWyslania()}" : "");
    }

    private void LoadChildren()
    {
        _dzieci.Children.Clear();
        foreach (var d in Repo.GetDzieci())
        {
            var lbl = new Label { Text = "👤 " + d.Imie, FontSize = 16, Padding = new Thickness(4, 8) };
            var tap = new TapGestureRecognizer();
            tap.Tapped += async (_, _) => await ChildActions(d);
            lbl.GestureRecognizers.Add(tap);
            _dzieci.Children.Add(lbl);
        }
        if (_dzieci.Children.Count == 0)
            _dzieci.Children.Add(new Label { Text = "Brak dzieci na liście.", TextColor = Theme.Szary });
    }

    private Task AddChild()
    {
        if (!string.IsNullOrWhiteSpace(_noweDziecko.Text))
        {
            Repo.AddDziecko(_noweDziecko.Text);
            _noweDziecko.Text = "";
            LoadChildren();
        }
        return Task.CompletedTask;
    }

    private async Task ChildActions(Dziecko d)
    {
        string a = await DisplayActionSheetAsync(d.Imie, "Anuluj", "Usuń", "Zmień imię");
        if (a == "Zmień imię")
        {
            string? imie = await DisplayPromptAsync("Zmień imię", "Nowe imię:", initialValue: d.Imie);
            if (!string.IsNullOrWhiteSpace(imie)) Repo.RenameDziecko(d.Id, imie);
        }
        else if (a == "Usuń" && await DisplayAlertAsync("Usunąć?", $"Usunąć {d.Imie}? Zajęcia zostaną, ale bez przypisanego dziecka.", "Usuń", "Anuluj"))
            Repo.DeleteDziecko(d.Id);
        LoadChildren();
    }
}
