using BudzetDomowy.Data;

namespace BudzetDomowy.Mobile.Pages;

/// <summary>Podsumowanie roku: suma na kategorię (albo dziecko) i suma na miesiąc – zaplanowane i zapłacone.</summary>
public class SummaryPage : ContentPage
{
    private int _rok = DateTime.Today.Year;
    private bool _wgDziecka;
    private readonly Label _lblRok = new() { FontSize = 18, FontAttributes = FontAttributes.Bold, HorizontalTextAlignment = TextAlignment.Center, VerticalTextAlignment = TextAlignment.Center };
    private readonly VerticalStackLayout _body = new() { Padding = new Thickness(12, 0, 12, 16), Spacing = 2 };

    public SummaryPage()
    {
        Title = "Podsumowanie roczne";
        BackgroundColor = Theme.Tlo;

        var nav = new Grid { ColumnDefinitions = { new(GridLength.Auto), new(GridLength.Star), new(GridLength.Auto) }, Padding = new Thickness(8, 4) };
        nav.Add(Nav("◀", -1), 0);
        nav.Add(_lblRok, 1);
        nav.Add(Nav("▶", 1), 2);

        var tryb = new Picker { ItemsSource = new[] { "wg kategorii", "wg dziecka" }, SelectedIndex = 0, Margin = new Thickness(12, 0) };
        tryb.SelectedIndexChanged += (_, _) => { _wgDziecka = tryb.SelectedIndex == 1; Reload(); };

        Content = new ScrollView { Content = new VerticalStackLayout { Children = { nav, tryb, _body } } };
        Reload();
    }

    private Button Nav(string t, int d)
    {
        var b = new Button { Text = t, BackgroundColor = Colors.Transparent, TextColor = Theme.Primary, FontSize = 20, WidthRequest = 56 };
        b.Clicked += (_, _) => { _rok += d; Reload(); };
        return b;
    }

    private void Reload()
    {
        _lblRok.Text = _rok.ToString();
        _body.Children.Clear();
        var rows = Repo.GetPodsumowanieRoku(_rok, _wgDziecka);
        if (rows.Count == 0)
        {
            _body.Children.Add(new Label { Text = "Brak płatności w tym roku.", TextColor = Theme.Szary, Margin = 20 });
            return;
        }

        _body.Children.Add(Section(_wgDziecka ? "Dzieci" : "Kategorie"));
        foreach (var g in rows.GroupBy(r => r.Grupa).OrderByDescending(g => g.Sum(r => r.Zaplanowane)))
            _body.Children.Add(Line(g.Key, g.Sum(r => r.Zaplanowane), g.Sum(r => r.Zaplacone)));
        _body.Children.Add(Line("RAZEM", rows.Sum(r => r.Zaplanowane), rows.Sum(r => r.Zaplacone), bold: true));

        _body.Children.Add(Section("Miesiące"));
        foreach (var g in rows.GroupBy(r => r.Miesiac).OrderBy(g => g.Key))
            _body.Children.Add(Line(Slowniki.MonthName(_rok, g.Key), g.Sum(r => r.Zaplanowane), g.Sum(r => r.Zaplacone)));
    }

    private static Label Section(string t) => new() { Text = t, FontSize = 16, FontAttributes = FontAttributes.Bold, TextColor = Theme.Primary, Margin = new Thickness(0, 14, 0, 4) };

    private static View Line(string name, decimal plan, decimal paid, bool bold = false)
    {
        var g = new Grid { ColumnDefinitions = { new(GridLength.Star), new(GridLength.Auto) }, Padding = new Thickness(10, 8), BackgroundColor = Colors.White };
        g.Add(new Label { Text = name, FontAttributes = bold ? FontAttributes.Bold : FontAttributes.None, VerticalTextAlignment = TextAlignment.Center }, 0);
        g.Add(new Label
        {
            HorizontalTextAlignment = TextAlignment.End, FontSize = 13,
            FormattedText = new FormattedString
            {
                Spans =
                {
                    new Span { Text = Slowniki.Money(plan), FontAttributes = FontAttributes.Bold },
                    new Span { Text = "\nzapłacono " + Slowniki.Money(paid), TextColor = paid >= plan ? Theme.Primary : Theme.Szary }
                }
            }
        }, 1);
        return g;
    }
}
