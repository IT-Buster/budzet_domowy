using BudzetDomowy.Data;
using BudzetDomowy.Sync;

namespace BudzetDomowy.Mobile.Pages;

/// <summary>Stałe opłaty (rachunki i zobowiązania) albo zajęcia dzieci.</summary>
public class ObligationsPage : ContentPage
{
    private readonly bool _zajecia;
    private readonly CollectionView _list = new() { SelectionMode = SelectionMode.None };
    private readonly Label _lblSum = new() { FontSize = 13, TextColor = Theme.Szary };
    private bool _pokazNieaktywne;

    public ObligationsPage(bool zajecia)
    {
        _zajecia = zajecia;
        Title = zajecia ? "Zajęcia dzieci" : "Rachunki i zobowiązania";
        BackgroundColor = Theme.Tlo;

        ToolbarItems.Add(new ToolbarItem("Dodaj", null, async () => await Navigation.PushAsync(new ObligationPage(null, _zajecia))));
        ToolbarItems.Add(new ToolbarItem("Nieaktywne", null, () => { _pokazNieaktywne = !_pokazNieaktywne; Reload(); }) { Order = ToolbarItemOrder.Secondary });

        _list.ItemTemplate = new DataTemplate(Cell);
        _list.EmptyView = new Label
        {
            Text = zajecia ? "Brak zajęć. Dodaj je przyciskiem „Dodaj”." : "Brak stałych opłat. Dodaj je przyciskiem „Dodaj”.",
            HorizontalTextAlignment = TextAlignment.Center, Margin = 30, TextColor = Theme.Szary
        };
        var refresh = new RefreshView { Content = _list, RefreshColor = Theme.Primary };
        refresh.Command = new Command(async () =>
        {
            await SyncService.Instance.SyncNowAsync();
            Reload();
            refresh.IsRefreshing = false;
        });

        var grid = new Grid { RowDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) } };
        grid.Add(new SyncBar(), 0, 0);
        grid.Add(refresh, 0, 1);
        grid.Add(new Border { Content = _lblSum, Padding = new Thickness(12, 8), BackgroundColor = Colors.White, StrokeThickness = 0 }, 0, 2);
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

    private void Reload()
    {
        var list = Repo.GetZobowiazania()
            .Where(z => (z.Kategoria == Slowniki.KatZajecia) == _zajecia)
            .Where(z => _pokazNieaktywne || z.Aktywne)
            .ToList();
        _list.ItemsSource = list.Select(z => new ObligationVm(z, _zajecia)).ToList();
        var akt = list.Where(z => z.Aktywne).ToList();
        decimal mies = akt.Sum(z => z.KosztMiesieczny);
        _lblSum.Text = $"Aktywnych: {akt.Count}  •  średnio miesięcznie {Slowniki.Money(mies)}  •  rocznie {Slowniki.Money(mies * 12)}";
    }

    private View Cell()
    {
        var name = new Label { FontSize = 16, FontAttributes = FontAttributes.Bold, LineBreakMode = LineBreakMode.TailTruncation };
        name.SetBinding(Label.TextProperty, static (ObligationVm v) => v.Z.Nazwa);
        var sub = new Label { FontSize = 12, TextColor = Theme.Szary };
        sub.SetBinding(Label.TextProperty, static (ObligationVm v) => v.Opis);
        var amount = new Label { FontSize = 16, FontAttributes = FontAttributes.Bold, HorizontalTextAlignment = TextAlignment.End };
        amount.SetBinding(Label.TextProperty, static (ObligationVm v) => v.Kwota);
        var cykl = new Label { FontSize = 12, TextColor = Theme.Szary, HorizontalTextAlignment = TextAlignment.End };
        cykl.SetBinding(Label.TextProperty, static (ObligationVm v) => v.Cykl);

        var g = new Grid
        {
            ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) },
            RowDefinitions = { new(GridLength.Auto), new(GridLength.Auto) },
            ColumnSpacing = 8
        };
        g.Add(name, 0, 0);
        g.Add(sub, 0, 1);
        g.Add(amount, 1, 0);
        g.Add(cykl, 1, 1);

        var card = new Border
        {
            Content = g, Padding = new Thickness(12, 10), Margin = new Thickness(8, 4), StrokeThickness = 0,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 }
        };
        card.SetBinding(BackgroundColorProperty, static (ObligationVm v) => v.Kolor);
        var tap = new TapGestureRecognizer();
        tap.Tapped += async (s, _) =>
        {
            if ((s as BindableObject)?.BindingContext is ObligationVm vm)
                await Navigation.PushAsync(new ObligationPage(vm.Z, _zajecia));
        };
        card.GestureRecognizers.Add(tap);
        return card;
    }
}

public class ObligationVm(Zobowiazanie z, bool zajecia)
{
    public Zobowiazanie Z { get; } = z;
    public string Kwota => Slowniki.Money(Z.Kwota);
    public string Cykl => Z.CoIleMiesiecy == Zobowiazanie.CyklWybraneMiesiace
        ? $"Miesiące {Z.Harmonogram}, {Z.DzienPlatnosci}."
        : Slowniki.Cykl(Z.CoIleMiesiecy) + (Z.CoIleMiesiecy > 0 ? $", {Z.DzienPlatnosci}." : "");
    public string Opis => zajecia
        ? string.Join("  •  ", new[] { Z.DzieckoImie, Z.Harmonogram, Z.Miejsce }.Where(s => s.Length > 0))
        : (Z.Kategoria + (Z.Lokalizacja.Length > 0 ? "  •  " + Z.Lokalizacja : "") + (Z.DzieckoImie.Length > 0 ? "  •  " + Z.DzieckoImie : "") + (Z.Aktywne ? "" : "  •  nieaktywne"));
    public Color Kolor => Z.Aktywne ? Theme.Karta : Theme.Nieaktywne;
}
