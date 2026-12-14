using BudzetDomowy.Data;
using BudzetDomowy.Sync;

namespace BudzetDomowy.Mobile.Pages;

/// <summary>
/// Wydatki z wyciągów bankowych (importowanych w programie na komputerze): sumy wg kategorii i lista operacji w miesiącu.
/// Dotknięcie kategorii pokazuje tylko jej operacje, dotknięcie operacji pozwala zmienić kategorię.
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

    public ExpensesPage()
    {
        Title = "Wydatki";
        BackgroundColor = Theme.Tlo;

        var nav = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) }, Padding = new Thickness(8, 4) };
        nav.Add(NavBtn("◀", -1), 0);
        nav.Add(_lblMonth, 1);
        nav.Add(NavBtn("▶", 1), 2);

        _refresh.RefreshColor = Theme.Primary;
        _refresh.Content = new ScrollView { Content = new VerticalStackLayout { Children = { _kategorie, _operacje } } };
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
                foreach (var s in sumy) _kategorie.Children.Add(KategoriaRow(s));
            }

            var liczone = sumy.Where(s => s.Kategoria != Slowniki.KatPrzelewWlasny).ToList();
            decimal wydatki = -liczone.Where(s => s.Suma < 0).Sum(s => s.Suma);
            decimal wplywy = liczone.Where(s => s.Suma > 0).Sum(s => s.Suma);
            _lblSum.Text = $"Wydatki {Slowniki.Money(wydatki)}  •  wpływy {Slowniki.Money(wplywy)}  •  bilans {Slowniki.Money(wplywy - wydatki)}";

            _operacje.Children.Clear();
            var ops = RepoOperacje.GetOperacje(rok, mies, _kategoria);
            if (ops.Count > 0)
            {
                _operacje.Children.Add(Section(_kategoria is null ? "Operacje" : $"Operacje: {_kategoria} (dotknij kategorii, aby pokazać wszystkie)"));
                foreach (var o in ops) _operacje.Children.Add(OperacjaRow(o));
            }
        }
        catch (Exception ex) { _ = DisplayAlertAsync("Błąd", ex.Message, "OK"); }
    }

    private static Label Section(string t) => new() { Text = t, FontSize = 15, FontAttributes = FontAttributes.Bold, TextColor = Theme.Primary, Margin = new Thickness(4, 12, 0, 4) };

    private View KategoriaRow(KategoriaSuma s)
    {
        bool wybrana = s.Kategoria == _kategoria;
        var g = new Grid
        {
            ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) },
            Padding = new Thickness(12, 9),
            BackgroundColor = wybrana ? Theme.Oplacone : Colors.White
        };
        g.Add(new Label { Text = $"{s.Kategoria}  ({s.Liczba})", FontAttributes = wybrana ? FontAttributes.Bold : FontAttributes.None,
            TextColor = s.Kategoria == Slowniki.KatPrzelewWlasny ? Theme.Szary : Colors.Black }, 0);
        g.Add(new Label { Text = Slowniki.Money(s.Suma), FontAttributes = FontAttributes.Bold, HorizontalTextAlignment = TextAlignment.End,
            TextColor = s.Suma > 0 ? Theme.Primary : Colors.Black }, 1);
        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) => { _kategoria = wybrana ? null : s.Kategoria; Reload(); };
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
        tap.Tapped += async (_, _) => await ZmienKategorie(o);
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
}
