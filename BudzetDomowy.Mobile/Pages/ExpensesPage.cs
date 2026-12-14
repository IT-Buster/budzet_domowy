using BudzetDomowy.Data;
using BudzetDomowy.Sync;

namespace BudzetDomowy.Mobile.Pages;

/// <summary>
/// Wydatki z wyciągów bankowych (importowanych w programie na komputerze): sumy wg kategorii i lista operacji w miesiącu.
/// Dotknięcie kategorii pokazuje tylko jej operacje. Dotknięcie operacji: zmiana kategorii, dodanie jako rachunek albo zajęcia,
/// przypisanie do płatności z listy.
/// </summary>
public class ExpensesPage : ContentPage
{
    private int _ym = Repo.CurrentYm;
    private bool _pierwszyRaz = true;
    private string? _kategoria;

    private readonly Label _lblMonth = new() { FontSize = 18, FontAttributes = FontAttributes.Bold, HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center };
    private readonly Label _lblSum = new() { FontSize = 13, TextColor = Theme.Szary };
    private readonly VerticalStackLayout _kategorie = new() { Spacing = 2, Padding = new Thickness(8, 0) };
    private readonly VerticalStackLayout _operacje = new() { Spacing = 2, Padding = new Thickness(8, 0, 8, 16) };
    private readonly RefreshView _refresh = new();
    private readonly Entry _szukaj = new() { Placeholder = "🔍 Szukaj (np. biedronka)", ClearButtonVisibility = ClearButtonVisibility.WhileEditing };
    private readonly Entry _kwotaOd = new() { Placeholder = "kwota od", Keyboard = Keyboard.Numeric };
    private readonly Entry _kwotaDo = new() { Placeholder = "do", Keyboard = Keyboard.Numeric };
    private readonly Picker _sortuj = new() { Title = "Sortuj", ItemsSource = Sortowania.Select(x => x.Nazwa).ToList(), SelectedIndex = 0 };
    private readonly Switch _wszystkieMiesiace = new();
    private CancellationTokenSource? _opoznienie;

    private static readonly (string Nazwa, SortOperacji Sort, bool Malejaco)[] Sortowania =
    {
        ("Data: najnowsze", SortOperacji.Data, true),
        ("Data: najstarsze", SortOperacji.Data, false),
        ("Kwota: największe", SortOperacji.Kwota, true),
        ("Kwota: najmniejsze", SortOperacji.Kwota, false),
        ("Opis: A–Z", SortOperacji.Opis, false),
        ("Kategoria: A–Z", SortOperacji.Kategoria, false),
    };

    public ExpensesPage()
    {
        Title = "Wydatki";
        BackgroundColor = Theme.Tlo;

        var nav = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) }, Padding = new Thickness(8, 4) };
        nav.Add(NavBtn("◀", -1), 0);
        nav.Add(_lblMonth, 1);
        nav.Add(NavBtn("▶", 1), 2);

        _refresh.RefreshColor = Theme.Primary;
        var filtry = new VerticalStackLayout
        {
            Padding = new Thickness(12, 4), Spacing = 2, BackgroundColor = Colors.White,
            Children =
            {
                _szukaj,
                new Grid
                {
                    ColumnDefinitions = { new(GridLength.Star), new(GridLength.Star), new(GridLength.Star) }, ColumnSpacing = 6,
                    Children = { _kwotaOd, WithColumn(_kwotaDo, 1), WithColumn(_sortuj, 2) }
                },
                new HorizontalStackLayout { Spacing = 8, Children = { _wszystkieMiesiace,
                    new Label { Text = "we wszystkich miesiącach", VerticalTextAlignment = TextAlignment.Center, FontSize = 14 } } },
            }
        };
        foreach (var e in new[] { _szukaj, _kwotaOd, _kwotaDo }) e.TextChanged += (_, _) => OdswiezPoChwili();
        _sortuj.SelectedIndexChanged += (_, _) => Reload();
        _wszystkieMiesiace.Toggled += (_, _) => Reload();

        _refresh.Content = new ScrollView { Content = new VerticalStackLayout { Children = { filtry, _kategorie, _operacje } } };
        _refresh.Command = new Command(async () =>
        {
            await SyncService.Instance.SyncNowAsync();
            Reload();
            _refresh.IsRefreshing = false;
        });

        var grid = new Grid { RowDefinitions = { new(GridLength.Auto), new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) } };
        grid.Add(new SyncBar(), 0, 0);
        grid.Add(nav, 0, 1);
        grid.Add(_refresh, 0, 2);
        grid.Add(new Border { Content = _lblSum, Padding = new Thickness(12, 8), BackgroundColor = Colors.White, StrokeThickness = 0 }, 0, 3);
        Content = grid;

        Action onData = () => MainThread.BeginInvokeOnMainThread(Reload);
        Loaded += (_, _) => SyncService.Instance.DataChanged += onData;
        Unloaded += (_, _) => SyncService.Instance.DataChanged -= onData;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        Reload();
    }

    private Button NavBtn(string text, int d)
    {
        var b = new Button { Text = text, BackgroundColor = Colors.Transparent, TextColor = Theme.Primary, FontSize = 20, WidthRequest = 56 };
        b.Clicked += (_, _) => { _ym += d; _kategoria = null; Reload(); };
        return b;
    }

    private void Reload()
    {
        try
        {
            if (_pierwszyRaz && RepoOperacje.OstatniMiesiac() is (int r0, int m0))
            {
                _ym = Math.Min(Repo.CurrentYm, Repo.Ym(r0, m0));
                _pierwszyRaz = false;
            }

            var (rok, mies) = Repo.FromYm(_ym);
            _lblMonth.Text = Slowniki.MonthName(rok, mies);

            var sumy = RepoOperacje.GetSumyKategorii(rok, mies);
            _kategorie.Children.Clear();
            if (sumy.Count == 0)
                _kategorie.Children.Add(new Label
                {
                    Text = "Brak operacji w tym miesiącu.\nWyciągi z banku importuje się w programie na komputerze (zakładka „Wydatki”), a tu pojawiają się po synchronizacji.",
                    TextColor = Theme.Szary, Margin = 20, HorizontalTextAlignment = TextAlignment.Center
                });
            else
            {
                _kategorie.Children.Add(Section("Kategorie"));
                _kategorie.Children.Add(KategoriaRow(new KategoriaSuma(Wszystkie, 0, sumy.Sum(s => s.Liczba))));
                foreach (var s in sumy) _kategorie.Children.Add(KategoriaRow(s));
            }

            var liczone = sumy.Where(s => s.Kategoria != Slowniki.KatPrzelewWlasny).ToList();
            decimal wydatki = -liczone.Where(s => s.Suma < 0).Sum(s => s.Suma);
            decimal wplywy = liczone.Where(s => s.Suma > 0).Sum(s => s.Suma);
            _lblSum.Text = $"Wydatki {Slowniki.Money(wydatki)}  •  wpływy {Slowniki.Money(wplywy)}  •  bilans {Slowniki.Money(wplywy - wydatki)}";

            _operacje.Children.Clear();
            bool okOd = RepoOperacje.TryKwota(_kwotaOd.Text, out var od), okDo = RepoOperacje.TryKwota(_kwotaDo.Text, out var @do);
            var (_, sort, malejaco) = Sortowania[Math.Max(0, _sortuj.SelectedIndex)];
            var zrodlo = _wszystkieMiesiace.IsToggled ? RepoOperacje.GetWszystkieOperacje(_kategoria) : RepoOperacje.GetOperacje(rok, mies, _kategoria);
            var ops = RepoOperacje.Filtruj(zrodlo, _szukaj.Text, okOd ? od : null, okDo ? @do : null, sort, malejaco);
            bool filtr = (_szukaj.Text ?? "").Trim().Length > 0 || od is not null || @do is not null || _wszystkieMiesiace.IsToggled;
            string tytul = (_kategoria is null ? "Operacje" : $"Operacje: {_kategoria}") + (filtr ? $" – znaleziono {ops.Count}" : "");
            if (!okOd || !okDo) tytul += " (niepoprawna kwota)";
            _operacje.Children.Add(Section(tytul));
            // przy dużych listach (wszystkie miesiące) pokazujemy pierwsze 300
            foreach (var o in ops.Take(300)) _operacje.Children.Add(OperacjaRow(o));
            if (ops.Count > 300)
                _operacje.Children.Add(new Label { Text = $"…i {ops.Count - 300} więcej – zawęź wyszukiwanie.", TextColor = Theme.Szary, Margin = 12 });
            if (filtr)
            {
                decimal wyd = -ops.Where(o => o.Kwota < 0 && o.Kategoria != Slowniki.KatPrzelewWlasny).Sum(o => o.Kwota);
                decimal wpl = ops.Where(o => o.Kwota > 0 && o.Kategoria != Slowniki.KatPrzelewWlasny).Sum(o => o.Kwota);
                _lblSum.Text = $"Znaleziono {ops.Count}  •  wydatki {Slowniki.Money(wyd)}  •  wpływy {Slowniki.Money(wpl)}";
            }
        }
        catch (Exception ex) { _ = DisplayAlertAsync("Błąd", ex.Message, "OK"); }
    }

    private static Label Section(string t) => new() { Text = t, FontSize = 15, FontAttributes = FontAttributes.Bold, TextColor = Theme.Primary, Margin = new Thickness(4, 12, 0, 4) };

    /// <summary>Wiersz „Wszystkie” na liście kategorii.</summary>
    private const string Wszystkie = "Wszystkie";

    private void OdswiezPoChwili()
    {
        _opoznienie?.Cancel();
        var cts = _opoznienie = new CancellationTokenSource();
        Task.Delay(400, cts.Token).ContinueWith(t => { if (!t.IsCanceled) MainThread.BeginInvokeOnMainThread(Reload); }, TaskScheduler.Default);
    }

    private static View WithColumn(View v, int col) { Grid.SetColumn(v, col); return v; }

    private View KategoriaRow(KategoriaSuma s)
    {
        bool wszystkie = s.Kategoria == Wszystkie;
        bool wybrana = wszystkie ? _kategoria is null : s.Kategoria == _kategoria;
        var g = new Grid
        {
            ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) },
            Padding = new Thickness(12, 9),
            BackgroundColor = wybrana ? Theme.Oplacone : Colors.White
        };
        g.Add(new Label { Text = $"{s.Kategoria}  ({s.Liczba})", FontAttributes = wybrana ? FontAttributes.Bold : FontAttributes.None,
            TextColor = s.Kategoria == Slowniki.KatPrzelewWlasny ? Theme.Szary : Colors.Black }, 0);
        if (!wszystkie)
            g.Add(new Label { Text = Slowniki.Money(s.Suma), FontAttributes = FontAttributes.Bold, HorizontalTextAlignment = TextAlignment.End,
                TextColor = s.Suma > 0 ? Theme.Primary : Colors.Black }, 1);
        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) => { _kategoria = wszystkie || wybrana ? null : s.Kategoria; Reload(); };
        g.GestureRecognizers.Add(tap);
        return g;
    }

    private View OperacjaRow(Operacja o)
    {
        var g = new Grid
        {
            ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) },
            RowDefinitions = { new(GridLength.Auto), new(GridLength.Auto) },
            Padding = new Thickness(12, 8),
            ColumnSpacing = 8,
            BackgroundColor = o.PlatnoscId is null ? Colors.White : Theme.Oplacone
        };
        g.Add(new Label { Text = o.Opis, FontSize = 15, LineBreakMode = LineBreakMode.TailTruncation }, 0, 0);
        g.Add(new Label { Text = $"{Slowniki.Date(o.DataOperacji)}  •  {o.Kategoria}  •  {o.Bank}" + (o.PlatnoscId is null ? "" : "  •  ✓ opłaca rachunek"),
            FontSize = 12, TextColor = Theme.Szary, LineBreakMode = LineBreakMode.TailTruncation }, 0, 1);
        g.Add(new Label { Text = Slowniki.Money(o.Kwota), FontSize = 15, FontAttributes = FontAttributes.Bold, HorizontalTextAlignment = TextAlignment.End,
            TextColor = o.Kwota > 0 ? Theme.Primary : Colors.Black }, 1, 0);
        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) => await Akcje(o);
        g.GestureRecognizers.Add(tap);
        return g;
    }

    private async Task ZmienKategorie(Operacja o)
    {
        var kategorie = RepoOperacje.Kategorie();
        string wybor = await DisplayActionSheetAsync($"{o.Opis}\n{Slowniki.Money(o.Kwota)} – kategoria:", "Anuluj", null,
            kategorie.Append("Inna (wpisz)…").ToArray());
        if (wybor is null or "Anuluj") return;
        if (wybor == "Inna (wpisz)…")
            wybor = await DisplayPromptAsync("Kategoria", "Nazwa kategorii:", initialValue: o.Kategoria) ?? "";
        if (string.IsNullOrWhiteSpace(wybor) || wybor == o.Kategoria) return;
        RepoOperacje.SetKategoria(o.Id, wybor);
        Reload();
    }

    private const string AKategoria = "Zmień kategorię", ARachunek = "Dodaj jako rachunek / opłatę", AZajecia = "Dodaj jako zajęcia dziecka",
        APrzypisz = "Przypisz do płatności z listy", AOdlacz = "Odłącz od płatności";

    private async Task Akcje(Operacja o)
    {
        var opcje = new List<string> { AKategoria, ARachunek, AZajecia, APrzypisz };
        if (o.PlatnoscId is not null) opcje.Add(AOdlacz);
        string? wybor = await DisplayActionSheetAsync($"{o.Opis}\n{Slowniki.Date(o.DataOperacji)}  {Slowniki.Money(o.Kwota)}", "Anuluj", null, opcje.ToArray());
        try
        {
            switch (wybor)
            {
                case AKategoria: await ZmienKategorie(o); break;
                case ARachunek: await DodajZobowiazanie(o, false); break;
                case AZajecia: await DodajZobowiazanie(o, true); break;
                case APrzypisz: await Przypisz(o); break;
                case AOdlacz:
                    var p = RepoOperacje.OplacanaPlatnosc(o.PlatnoscId);
                    if (await DisplayAlertAsync("Odłączyć?", $"Odłączyć od płatności „{p?.Nazwa}” ({Slowniki.Date(p?.Termin)})? Płatność wróci do nieopłaconych.", "Odłącz", "Anuluj"))
                    {
                        RepoOperacje.Odlacz(o);
                        Reload();
                    }
                    break;
            }
        }
        catch (Exception ex) { await DisplayAlertAsync("Błąd", ex.Message, "OK"); }
    }

    /// <summary>Nowy rachunek albo zajęcia wypełnione z operacji; po zapisie operacja opłaca płatność z jej miesiąca.</summary>
    private async Task DodajZobowiazanie(Operacja o, bool zajecia)
    {
        if (o.PlatnoscId is not null &&
            !await DisplayAlertAsync("Już przypisana", "Ta operacja opłaca już inną płatność. Przenieść ją do nowej pozycji?", "Tak", "Anuluj")) return;
        var z = RepoOperacje.NoweZobowiazanie(o, zajecia);
        await Navigation.PushAsync(new ObligationPage(z, zajecia, zapisane => RepoOperacje.PrzypiszDoZobowiazania(o, zapisane)));
    }

    private async Task Przypisz(Operacja o)
    {
        var lista = RepoOperacje.PlatnosciDoPrzypisania(o).Take(15).ToList();
        if (lista.Count == 0)
        {
            await DisplayAlertAsync("Brak płatności", "Nie ma nieopłaconych płatności z terminem w pobliżu tej operacji (±60 dni). Możesz dodać ją jako nowy rachunek albo zajęcia.", "OK");
            return;
        }
        var etykiety = lista.Select(p => $"{Slowniki.Date(p.Termin)}  {p.Nazwa}  {Slowniki.Money(p.Kwota)}" + (p.DzieckoImie.Length > 0 ? $"  ({p.DzieckoImie})" : "")).ToArray();
        string? wybor = await DisplayActionSheetAsync("Którą płatność opłaca ta operacja?", "Anuluj", null, etykiety);
        int i = Array.IndexOf(etykiety, wybor);
        if (i < 0) return;
        RepoOperacje.PrzypiszDoPlatnosci(o, lista[i]);
        Reload();
    }
}
