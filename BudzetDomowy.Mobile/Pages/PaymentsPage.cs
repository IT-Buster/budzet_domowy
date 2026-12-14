using BudzetDomowy.Data;
using BudzetDomowy.Sync;

namespace BudzetDomowy.Mobile.Pages;

/// <summary>Płatności wybranego miesiąca (albo wszystkie nieopłacone) z kolorami jak w wersji Windows.</summary>
public class PaymentsPage : ContentPage
{
    private int _ym = Repo.CurrentYm;
    private bool _wszystkieNieoplacone;

    private readonly Label _lblMonth = new() { FontSize = 18, FontAttributes = FontAttributes.Bold, HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center };
    private readonly Label _lblSum = new() { FontSize = 13, TextColor = Theme.Szary };
    private readonly CollectionView _list = new() { SelectionMode = SelectionMode.None };
    private readonly RefreshView _refresh = new();
    private readonly Button _prev, _next;

    public PaymentsPage()
    {
        Title = "Płatności";
        BackgroundColor = Theme.Tlo;

        _prev = NavBtn("◀", () => { _ym--; Reload(); });
        _next = NavBtn("▶", () => { _ym++; Reload(); });
        var nav = new Grid
        {
            ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) },
            Padding = new Thickness(8, 4)
        };
        nav.Add(_prev, 0);
        nav.Add(_lblMonth, 1);
        nav.Add(_next, 2);
        var tapMonth = new TapGestureRecognizer();
        tapMonth.Tapped += (_, _) => { _ym = Repo.CurrentYm; _wszystkieNieoplacone = false; Reload(); };
        _lblMonth.GestureRecognizers.Add(tapMonth);

        ToolbarItems.Add(new ToolbarItem("Nieopłacone", null, () =>
        {
            _wszystkieNieoplacone = !_wszystkieNieoplacone;
            Reload();
        }));

        _list.ItemTemplate = new DataTemplate(() => PaymentCell(OnTapped));
        _list.EmptyView = new Label { Text = "Brak płatności w tym miesiącu", HorizontalTextAlignment = TextAlignment.Center, Margin = 30, TextColor = Theme.Szary };
        _list.Footer = new ContentView { HeightRequest = 8 };
        _refresh.Content = _list;
        _refresh.RefreshColor = Theme.Primary;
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

    private static Button NavBtn(string text, Action a)
    {
        var b = new Button { Text = text, BackgroundColor = Colors.Transparent, TextColor = Theme.Primary, FontSize = 20, WidthRequest = 56 };
        b.Clicked += (_, _) => a();
        return b;
    }

    private void Reload()
    {
        try
        {
            Repo.EnsureGenerated(_ym);
            var (rok, mies) = Repo.FromYm(_ym);
            var list = _wszystkieNieoplacone ? Repo.GetNieoplacone() : Repo.GetPlatnosciMiesiaca(rok, mies);

            _lblMonth.Text = _wszystkieNieoplacone ? "Wszystkie nieopłacone" : Slowniki.MonthName(rok, mies);
            _prev.IsVisible = _next.IsVisible = !_wszystkieNieoplacone;
            _list.ItemsSource = list.Select(p => new PaymentVm(p, _wszystkieNieoplacone)).ToList();

            decimal razem = list.Sum(p => p.Kwota), opl = list.Where(p => p.Oplacone).Sum(p => p.Kwota);
            var (n, zal) = Repo.GetZalegle();
            _lblSum.Text = $"Razem {Slowniki.Money(razem)}  •  opłacone {Slowniki.Money(opl)}  •  zostało {Slowniki.Money(razem - opl)}" +
                           (n > 0 ? $"\nZaległości: {n} na {Slowniki.Money(zal)}" : "");
            _lblSum.TextColor = n > 0 ? Colors.DarkRed : Theme.Szary;
        }
        catch (Exception ex) { _ = DisplayAlertAsync("Błąd", ex.Message, "OK"); }
    }

    private async void OnTapped(PaymentVm vm) => await Navigation.PushAsync(new PaymentPage(vm.P));

    internal static View PaymentCell(Action<PaymentVm> onTap)
    {
        var name = new Label { FontSize = 16, FontAttributes = FontAttributes.Bold, LineBreakMode = LineBreakMode.TailTruncation };
        name.SetBinding(Label.TextProperty, static (PaymentVm v) => v.P.Nazwa);
        var sub = new Label { FontSize = 12, TextColor = Theme.Szary, LineBreakMode = LineBreakMode.TailTruncation };
        sub.SetBinding(Label.TextProperty, static (PaymentVm v) => v.Opis);
        var amount = new Label { FontSize = 16, FontAttributes = FontAttributes.Bold, HorizontalTextAlignment = TextAlignment.End };
        amount.SetBinding(Label.TextProperty, static (PaymentVm v) => v.Kwota);
        var status = new Label { FontSize = 12, HorizontalTextAlignment = TextAlignment.End };
        status.SetBinding(Label.TextProperty, static (PaymentVm v) => v.Status);

        var g = new Grid
        {
            ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) },
            RowDefinitions = { new(GridLength.Auto), new(GridLength.Auto) },
            ColumnSpacing = 8
        };
        g.Add(name, 0, 0);
        g.Add(sub, 0, 1);
        g.Add(amount, 1, 0);
        g.Add(status, 1, 1);

        var card = new Border
        {
            Content = g,
            Padding = new Thickness(12, 10),
            Margin = new Thickness(8, 4),
            StrokeThickness = 0,
            StrokeShape = new Microsoft.Maui.Controls.Shapes.RoundRectangle { CornerRadius = 10 }
        };
        card.SetBinding(BackgroundColorProperty, static (PaymentVm v) => v.Kolor);
        var tap = new TapGestureRecognizer();
        tap.Tapped += (s, _) => { if ((s as BindableObject)?.BindingContext is PaymentVm vm) onTap(vm); };
        card.GestureRecognizers.Add(tap);
        return card;
    }
}

public class PaymentVm(Platnosc p, bool pokazMiesiac = false)
{
    public Platnosc P { get; } = p;
    public string Kwota => Slowniki.Money(P.Kwota);

    public string Opis => string.Join("  •  ", new[]
    {
        "termin " + Slowniki.Date(P.Termin),
        pokazMiesiac ? Slowniki.MonthName(P.Rok, P.Miesiac) : null,
        P.DzieckoImie.Length > 0 ? P.DzieckoImie : P.Kategoria,
        P.Lokalizacja
    }.Where(s => !string.IsNullOrEmpty(s)));

    public string Status => P.Oplacone ? "✓ opłacone " + Slowniki.Date(P.DataZaplaty)
        : P.PoTerminie ? $"PO TERMINIE ({(DateTime.Today - P.Termin.Date).Days} dni)"
        : P.Wkrotce ? (P.Termin.Date == DateTime.Today ? "termin DZIŚ" : "wkrótce termin")
        : "do zapłaty";

    public Color Kolor => P.Oplacone ? Theme.Oplacone : P.PoTerminie ? Theme.PoTerminie : P.Wkrotce ? Theme.Wkrotce : Theme.Karta;
}
