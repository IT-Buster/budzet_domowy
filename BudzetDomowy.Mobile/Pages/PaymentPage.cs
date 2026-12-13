using BudzetDomowy.Data;

namespace BudzetDomowy.Mobile.Pages;

/// <summary>Opłacanie płatności: faktyczna kwota z faktury, data zapłaty, uwagi, kopiowanie numeru konta.</summary>
public class PaymentPage : ContentPage
{
    private readonly Platnosc _p;
    private readonly Entry _kwota;
    private readonly DatePicker _termin, _dataZaplaty;
    private readonly Switch _oplacone;
    private readonly Entry _uwagi;

    public PaymentPage(Platnosc p)
    {
        _p = p.Clone();
        Title = p.Nazwa;
        BackgroundColor = Theme.Tlo;

        _kwota = new Entry { Text = _p.Kwota.ToString("0.00"), Keyboard = Keyboard.Numeric, FontSize = 22 };
        _termin = new DatePicker { Date = _p.Termin, Format = "dd.MM.yyyy" };
        _oplacone = new Switch { IsToggled = _p.Oplacone, OnColor = Theme.Primary };
        _dataZaplaty = new DatePicker { Date = _p.DataZaplaty ?? DateTime.Today, Format = "dd.MM.yyyy", IsEnabled = _p.Oplacone };
        _oplacone.Toggled += (_, e) => _dataZaplaty.IsEnabled = e.Value;
        _uwagi = new Entry { Text = _p.Uwagi, Placeholder = "np. nr faktury" };

        var info = new Label
        {
            FontSize = 14,
            Text = string.Join("\n", new[]
            {
                $"{_p.Kategoria}{(_p.DzieckoImie.Length > 0 ? " • " + _p.DzieckoImie : "")}",
                $"Miesiąc: {Slowniki.MonthName(_p.Rok, _p.Miesiac)}",
                _p.Odbiorca.Length > 0 ? "Odbiorca: " + _p.Odbiorca : null,
                _p.NrKonta.Length > 0 ? "Konto: " + _p.NrKonta : null
            }.Where(s => s != null))
        };

        var oplRow = new HorizontalStackLayout { Spacing = 10, Children = { _oplacone, new Label { Text = "Opłacone", VerticalTextAlignment = TextAlignment.Center, FontSize = 16 } } };

        var stack = new VerticalStackLayout
        {
            Padding = 16,
            Spacing = 2,
            Children =
            {
                info,
                Theme.Caption("Kwota (zł)"), _kwota,
                Theme.Caption("Termin płatności"), _termin,
                Theme.Caption(""), oplRow,
                Theme.Caption("Data zapłaty"), _dataZaplaty,
                Theme.Caption("Uwagi"), _uwagi,
                new BoxView { HeightRequest = 12, Color = Colors.Transparent },
                Theme.Btn("Zapisz", Save),
            }
        };
        if (!_p.Oplacone)
            stack.Children.Add(Theme.Btn("Opłać dziś i zapisz", () => { _oplacone.IsToggled = true; _dataZaplaty.Date = DateTime.Today; return Save(); }));
        if (_p.NrKonta.Length > 0)
            stack.Children.Add(Theme.Btn("Kopiuj numer konta", async () =>
            {
                await Clipboard.SetTextAsync(_p.NrKonta.Replace(" ", ""));
                await DisplayAlertAsync("Skopiowano", "Numer konta jest w schowku – wklej go w aplikacji banku.", "OK");
            }, primary: false));
        stack.Children.Add(Theme.Btn("Usuń z tego miesiąca", Delete, primary: false));

        Content = new ScrollView { Content = stack };
    }

    private async Task Save()
    {
        if (!Theme.TryParseKwota(_kwota.Text, out decimal kwota))
        {
            await DisplayAlertAsync("Kwota", "Wpisz poprawną kwotę, np. 123,45", "OK");
            return;
        }
        _p.Kwota = kwota;
        _p.Termin = _termin.Date ?? _p.Termin;
        _p.Oplacone = _oplacone.IsToggled;
        _p.DataZaplaty = _p.Oplacone ? _dataZaplaty.Date : null;
        _p.Uwagi = _uwagi.Text ?? "";
        Repo.UpdatePlatnosc(_p);
        await Navigation.PopAsync();
    }

    private async Task Delete()
    {
        if (!await DisplayAlertAsync("Usunąć?",
                $"„{_p.Nazwa}” zniknie tylko z miesiąca {Slowniki.MonthName(_p.Rok, _p.Miesiac)}. Samo zobowiązanie zostaje.",
                "Usuń", "Anuluj")) return;
        Repo.DeletePlatnosc(_p.Id);
        await Navigation.PopAsync();
    }
}
