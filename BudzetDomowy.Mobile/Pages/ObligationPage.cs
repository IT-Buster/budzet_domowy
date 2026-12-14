using BudzetDomowy.Data;

namespace BudzetDomowy.Mobile.Pages;

/// <summary>Dodawanie i edycja stałej opłaty albo zajęć dziecka.</summary>
public class ObligationPage : ContentPage
{
    private readonly Zobowiazanie _z;
    private readonly bool _zajecia;
    private readonly bool _nowe;

    private readonly Entry _nazwa, _kwota, _odbiorca, _konto, _uwagi;
    private readonly Entry? _harmonogram, _miejsce;
    private readonly Picker _kategoria, _cykl, _dziecko;
    private readonly DatePicker _start, _koniec;
    private readonly Stepper _dzien;
    private readonly Label _lblDzien, _lblStart;
    private readonly Switch _maKoniec, _aktywne;
    private readonly List<Dziecko> _dzieci;

    private readonly Action<Zobowiazanie>? _poZapisie;

    /// <param name="poZapisie">dla nowej pozycji wypełnionej z operacji z wyciągu: co zrobić po zapisaniu (opłacić płatność tą operacją)</param>
    public ObligationPage(Zobowiazanie? z, bool zajecia, Action<Zobowiazanie>? poZapisie = null)
    {
        _poZapisie = poZapisie;
        _nowe = z == null || poZapisie != null;
        _zajecia = zajecia;
        _z = z?.Clone() ?? new Zobowiazanie
        {
            Kategoria = zajecia ? Slowniki.KatZajecia : "",
            DataStartu = DateTime.Today,
            DzienPlatnosci = Math.Min(DateTime.Today.Day, 28),
            // zajęcia domyślnie do końca roku szkolnego
            DataKonca = zajecia ? new DateTime(DateTime.Today.Month >= 7 ? DateTime.Today.Year + 1 : DateTime.Today.Year, 6, 30) : null
        };
        Title = _nowe ? (zajecia ? "Nowe zajęcia" : "Nowa opłata") : _z.Nazwa;
        BackgroundColor = Theme.Tlo;

        _nazwa = new Entry { Text = _z.Nazwa, Placeholder = zajecia ? "np. Basen" : "np. Prąd – Tauron" };

        var kategorie = zajecia ? new List<string> { Slowniki.KatZajecia } : Slowniki.Kategorie.ToList();
        if (!zajecia && _z.Kategoria.Length > 0 && !kategorie.Contains(_z.Kategoria)) kategorie.Add(_z.Kategoria);
        _kategoria = new Picker { ItemsSource = kategorie, SelectedItem = _z.Kategoria.Length > 0 ? _z.Kategoria : null, IsEnabled = !zajecia, Title = "wybierz" };

        _dzieci = new List<Dziecko> { new() { Id = "", Imie = zajecia ? "(wybierz dziecko)" : "(nie dotyczy)" } };
        _dzieci.AddRange(Repo.GetDzieci());
        _dziecko = new Picker { ItemsSource = _dzieci, ItemDisplayBinding = new Binding(nameof(Dziecko.Imie)) };
        _dziecko.SelectedIndex = Math.Max(0, _dzieci.FindIndex(d => d.Id == (_z.DzieckoId ?? "")));

        _kwota = new Entry { Text = _nowe ? "" : _z.Kwota.ToString("0.00"), Keyboard = Keyboard.Numeric, Placeholder = "0,00" };
        // „wybrane miesiące” (np. raty podatku) tylko przy rachunkach
        _cykle = Slowniki.Cykle.Where(c => !zajecia || c.CoIle != Zobowiazanie.CyklWybraneMiesiace).ToArray();
        _cykl = new Picker { ItemsSource = _cykle, ItemDisplayBinding = new Binding(nameof(CyklItem.Nazwa)) };
        _cykl.SelectedIndex = Math.Max(0, Array.FindIndex(_cykle, c => c.CoIle == _z.CoIleMiesiecy));
        _miesiace = new Entry
        {
            Text = _z.CoIleMiesiecy == Zobowiazanie.CyklWybraneMiesiace ? _z.Harmonogram : Slowniki.MiesiacePodatku,
            Placeholder = "np. 3,5,9,11", Keyboard = Keyboard.Text
        };
        _lblMiesiace = Theme.Caption("Miesiące płatności (np. raty podatku: 3,5,9,11)");

        _lblStart = Theme.Caption("Pierwsza płatność");
        _start = new DatePicker { Date = _z.DataStartu, Format = "dd.MM.yyyy" };
        _lblDzien = Theme.Caption("");
        _dzien = new Stepper { Minimum = 1, Maximum = 31, Increment = 1, Value = _z.DzienPlatnosci };
        _dzien.ValueChanged += (_, _) => UpdateState();
        _maKoniec = new Switch { IsToggled = _z.DataKonca != null, OnColor = Theme.Primary };
        _koniec = new DatePicker { Date = _z.DataKonca ?? DateTime.Today.AddYears(1), Format = "dd.MM.yyyy" };
        _maKoniec.Toggled += (_, _) => UpdateState();
        _cykl.SelectedIndexChanged += (_, _) => UpdateState();

        _odbiorca = new Entry { Text = _z.Odbiorca };
        _konto = new Entry { Text = _z.NrKonta, Keyboard = Keyboard.Numeric };
        _uwagi = new Entry { Text = _z.Uwagi };
        _aktywne = new Switch { IsToggled = _z.Aktywne, OnColor = Theme.Primary };

        var stack = new VerticalStackLayout { Padding = 16, Spacing = 2 };
        void Add(string caption, View v) { stack.Children.Add(Theme.Caption(caption)); stack.Children.Add(v); }
        Row Line(Switch sw, string text) => new(sw, text);

        Add("Nazwa", _nazwa);
        if (!zajecia) Add("Kategoria", _kategoria);
        Add("Dziecko", _dziecko);
        if (zajecia)
        {
            _harmonogram = new Entry { Text = _z.Harmonogram, Placeholder = "np. wt i czw 17:00–18:00" };
            _miejsce = new Entry { Text = _z.Miejsce, Placeholder = "miejsce / prowadzący" };
            Add("Kiedy", _harmonogram);
            Add("Gdzie", _miejsce);
        }
        else
        {
            var lok = Repo.GetLokalizacje();
            if (_z.Lokalizacja.Length > 0 && !lok.Contains(_z.Lokalizacja)) lok.Add(_z.Lokalizacja);
            lok.Insert(0, BezLokalizacji);
            _lokalizacja = new Picker { ItemsSource = lok, Title = "lokalizacja" };
            _lokalizacja.SelectedIndex = Math.Max(0, lok.IndexOf(_z.Lokalizacja));
            Add("Lokalizacja (dom / mieszkanie)", _lokalizacja);
        }
        Add("Kwota (zł)", _kwota);
        Add("Jak często", _cykl);
        stack.Children.Add(_lblMiesiace);
        stack.Children.Add(_miesiace);
        stack.Children.Add(_lblStart);
        stack.Children.Add(_start);
        stack.Children.Add(_lblDzien);
        stack.Children.Add(_dzien);
        stack.Children.Add(Theme.Caption(""));
        stack.Children.Add(Line(_maKoniec, "Ostatnia płatność (np. koniec kredytu, roku szkolnego)"));
        stack.Children.Add(_koniec);
        Add("Odbiorca", _odbiorca);
        Add("Numer konta", _konto);
        Add("Uwagi", _uwagi);
        stack.Children.Add(Theme.Caption(""));
        stack.Children.Add(Line(_aktywne, "Aktywne (tworzy płatności co miesiąc)"));
        stack.Children.Add(new BoxView { HeightRequest = 12, Color = Colors.Transparent });
        stack.Children.Add(Theme.Btn("Zapisz", Save));
        if (!_nowe) stack.Children.Add(Theme.Btn("Usuń", Delete, primary: false));

        Content = new ScrollView { Content = stack };
        UpdateState();
    }

    private sealed class Row : HorizontalStackLayout
    {
        public Row(Switch sw, string text)
        {
            Spacing = 10;
            Children.Add(sw);
            Children.Add(new Label { Text = text, VerticalTextAlignment = TextAlignment.Center, FontSize = 14 });
        }
    }

    private int Cykl => (_cykl.SelectedItem as CyklItem)?.CoIle ?? 1;
    private readonly CyklItem[] _cykle;
    private readonly Entry _miesiace;
    private readonly Label _lblMiesiace;
    private readonly Picker? _lokalizacja;
    private const string BezLokalizacji = "(bez lokalizacji)";

    private void UpdateState()
    {
        bool jednorazowo = Cykl == 0;
        _lblStart.Text = jednorazowo ? "Termin płatności" : "Pierwsza płatność";
        _miesiace.IsVisible = _lblMiesiace.IsVisible = Cykl == Zobowiazanie.CyklWybraneMiesiace;
        _lblDzien.Text = $"Dzień płatności w miesiącu: {(int)_dzien.Value}";
        _lblDzien.IsVisible = _dzien.IsVisible = !jednorazowo;
        _maKoniec.IsEnabled = !jednorazowo;
        _koniec.IsVisible = !jednorazowo && _maKoniec.IsToggled;
    }

    private async Task Save()
    {
        string kat = _zajecia ? Slowniki.KatZajecia : (_kategoria.SelectedItem as string ?? "");
        if (string.IsNullOrWhiteSpace(_nazwa.Text)) { await DisplayAlertAsync("Brak nazwy", "Podaj nazwę.", "OK"); return; }
        if (kat.Length == 0) { await DisplayAlertAsync("Brak kategorii", "Wybierz kategorię.", "OK"); return; }
        if (!Theme.TryParseKwota(_kwota.Text, out decimal kwota)) { await DisplayAlertAsync("Kwota", "Wpisz poprawną kwotę, np. 123,45", "OK"); return; }
        var dziecko = _dziecko.SelectedItem as Dziecko;
        if (_zajecia && string.IsNullOrEmpty(dziecko?.Id) &&
            !await DisplayAlertAsync("Bez dziecka?", "Nie wybrano dziecka. Zapisać mimo to?", "Zapisz", "Anuluj")) return;
        DateTime start = _start.Date ?? DateTime.Today;
        DateTime? koniec = Cykl != 0 && _maKoniec.IsToggled ? _koniec.Date : null;
        if (koniec < start) { await DisplayAlertAsync("Daty", "Ostatnia płatność nie może być przed pierwszą.", "OK"); return; }

        _z.Nazwa = _nazwa.Text.Trim();
        _z.Kategoria = kat;
        _z.DzieckoId = string.IsNullOrEmpty(dziecko?.Id) ? null : dziecko.Id;
        var miesiace = new Zobowiazanie { Harmonogram = _miesiace.Text ?? "" }.WybraneMiesiace;
        if (Cykl == Zobowiazanie.CyklWybraneMiesiace && miesiace.Count == 0)
        {
            await DisplayAlertAsync("Miesiące", "Podaj miesiące płatności, np. 3,5,9,11.", "OK");
            return;
        }
        _z.Harmonogram = _harmonogram?.Text
            ?? (Cykl == Zobowiazanie.CyklWybraneMiesiace ? Zobowiazanie.MiesiaceTekst(miesiace) : "");
        _z.Miejsce = _miejsce?.Text
            ?? (_lokalizacja?.SelectedItem is string l && l != BezLokalizacji ? l : (_lokalizacja is null ? _z.Miejsce : ""));
        _z.Kwota = kwota;
        _z.CoIleMiesiecy = Cykl;
        _z.DataStartu = start;
        _z.DzienPlatnosci = (int)_dzien.Value;
        _z.DataKonca = koniec;
        _z.Odbiorca = _odbiorca.Text ?? "";
        _z.NrKonta = _konto.Text ?? "";
        _z.Uwagi = _uwagi.Text ?? "";
        _z.Aktywne = _aktywne.IsToggled;

        Repo.SaveZobowiazanie(_z);
        _poZapisie?.Invoke(_z);
        await Navigation.PopAsync();
    }

    private async Task Delete()
    {
        int paid = Repo.CountPaid(_z.Id);
        if (paid > 0)
        {
            string wybor = await DisplayActionSheetAsync(
                $"„{_z.Nazwa}” ma {paid} opłaconych płatności w historii.", "Anuluj", null,
                "Oznacz jako nieaktywne (historia zostaje)", "Usuń całkowicie z historią");
            if (wybor == null || wybor == "Anuluj") return;
            if (wybor.StartsWith("Oznacz"))
            {
                _z.Aktywne = false;
                Repo.SaveZobowiazanie(_z);
                await Navigation.PopAsync();
                return;
            }
        }
        else if (!await DisplayAlertAsync("Usunąć?", $"Usunąć „{_z.Nazwa}”?", "Usuń", "Anuluj")) return;

        Repo.DeleteZobowiazanie(_z.Id);
        await Navigation.PopAsync();
    }
}
