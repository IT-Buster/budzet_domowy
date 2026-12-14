using BudzetDomowy.Data;

namespace BudzetDomowy.Forms;

/// <summary>Dodawanie / edycja zobowiązania lub zajęć dziecka.</summary>
public class ObligationForm : Form
{
    public Zobowiazanie Result { get; }

    private readonly bool _zajecia;
    private readonly TextBox _txtNazwa, _txtOdbiorca, _txtKonto, _txtUwagi;
    private readonly TextBox? _txtMiejsce, _txtHarm;
    private readonly ComboBox _cmbKat, _cmbDziecko, _cmbCykl;
    private readonly ComboBox? _cmbLokalizacja;
    private readonly TextBox _txtMiesiace;
    private readonly Label _lblMiesiace;
    private readonly NumericUpDown _numKwota, _numDzien;
    private readonly DateTimePicker _dtStart, _dtKoniec;
    private readonly CheckBox _chkKoniec, _chkAktywne;
    private readonly Label _lblStart;

    /// <param name="nowe">true = z to wstępnie wypełnione nowe zobowiązanie (np. z operacji z wyciągu)</param>
    public ObligationForm(Zobowiazanie? z, bool zajecia, bool nowe = false)
    {
        _zajecia = zajecia;
        Result = z?.Clone() ?? new Zobowiazanie
        {
            Kategoria = zajecia ? Ui.KatZajecia : Ui.Kategorie[0],
            DataStartu = DateTime.Today,
            DzienPlatnosci = DateTime.Today.Day
        };

        string co = zajecia ? "zajęcia" : "zobowiązanie";
        Text = z == null || nowe ? $"Nowe {co}" : $"Edycja: {z.Nazwa}";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;

        var t = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Padding = new Padding(12), Dock = DockStyle.Fill };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 340));

        Label Row(string label, Control c)
        {
            var l = new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 7, 10, 3) };
            t.Controls.Add(l);
            c.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            t.Controls.Add(c);
            return l;
        }

        _txtNazwa = new TextBox { Text = Result.Nazwa, PlaceholderText = zajecia ? "np. Basen, Angielski, Piłka nożna" : "np. Prąd – Tauron" };
        Row("Nazwa:", _txtNazwa);

        _cmbKat = new ComboBox { DropDownStyle = ComboBoxStyle.DropDown };
        if (zajecia)
        {
            _cmbKat.Items.Add(Ui.KatZajecia);
            _cmbKat.Enabled = false;
        }
        else _cmbKat.Items.AddRange(Ui.Kategorie);
        _cmbKat.Text = Result.Kategoria;
        Row("Kategoria:", _cmbKat);

        _cmbDziecko = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        _cmbDziecko.Items.Add(new Dziecko { Id = "", Imie = zajecia ? "(wybierz dziecko)" : "(nie dotyczy)" });
        foreach (var d in Repo.GetDzieci()) _cmbDziecko.Items.Add(d);
        _cmbDziecko.SelectedIndex = Math.Max(0, _cmbDziecko.Items.Cast<Dziecko>().ToList().FindIndex(d => d.Id == Result.DzieckoId));
        var dzieckoPanel = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        _cmbDziecko.Width = 200;
        dzieckoPanel.Controls.Add(_cmbDziecko);
        dzieckoPanel.Controls.Add(Ui.Btn("Dzieci...", (_, _) => ManageChildren()));
        Row("Dziecko:", dzieckoPanel);

        if (zajecia)
        {
            _txtHarm = new TextBox { Text = Result.Harmonogram, PlaceholderText = "np. wt i czw 17:00–18:00" };
            Row("Kiedy:", _txtHarm);
            _txtMiejsce = new TextBox { Text = Result.Miejsce, PlaceholderText = "np. Szkoła Podstawowa nr 5, sala 12" };
            Row("Miejsce / prowadzący:", _txtMiejsce);
        }
        else
        {
            // lokalizacja (dom / mieszkanie), żeby grupować rachunki; można wpisać własną
            _cmbLokalizacja = new ComboBox { DropDownStyle = ComboBoxStyle.DropDown, Text = Result.Lokalizacja };
            _cmbLokalizacja.Items.AddRange(Repo.GetLokalizacje().Cast<object>().ToArray());
            Row("Lokalizacja:", Ui.Podpowiedz(_cmbLokalizacja, "Którego domu / mieszkania dotyczy rachunek – pozwala grupować płatności.\nMożesz wpisać własną nazwę."));
        }

        _numKwota = new NumericUpDown { DecimalPlaces = 2, Maximum = 10_000_000, Increment = 10, ThousandsSeparator = true, Value = Result.Kwota };
        Row(zajecia ? "Opłata [zł]:" : "Kwota [zł]:", _numKwota);
        if (!zajecia)
            Row("", new Label
            {
                Text = "Przy rachunkach o zmiennej kwocie (prąd, gaz) wpisz kwotę\nszacunkową – faktyczną poprawisz przy opłacaniu.",
                AutoSize = true, ForeColor = Color.DimGray
            });

        _cmbCykl = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        // „wybrane miesiące” tylko dla rachunków (przy zajęciach pole Harmonogram opisuje godziny zajęć)
        var cykle = Ui.Cykle.Where(c => !zajecia || c.CoIle != Zobowiazanie.CyklWybraneMiesiace).ToArray();
        _cmbCykl.Items.AddRange(cykle);
        _cmbCykl.SelectedItem = cykle.FirstOrDefault(c => c.CoIle == Result.CoIleMiesiecy) ?? cykle[0];
        Row("Jak często:", _cmbCykl);
        _txtMiesiace = new TextBox
        {
            Text = Result.CoIleMiesiecy == Zobowiazanie.CyklWybraneMiesiace ? Result.Harmonogram : Slowniki.MiesiacePodatku,
            PlaceholderText = "np. 3,5,9,11"
        };
        _lblMiesiace = Row("Miesiące płatności:", Ui.Podpowiedz(_txtMiesiace,
            "Numery miesięcy po przecinku. Raty podatku od nieruchomości: 3,5,9,11 (15 marca, maja, września, listopada)."));

        _dtStart = new DateTimePicker { Format = DateTimePickerFormat.Short, Value = Result.DataStartu };
        _lblStart = Row("Pierwsza płatność:", _dtStart);

        _numDzien = new NumericUpDown { Minimum = 1, Maximum = 31, Value = Math.Clamp(Result.DzienPlatnosci, 1, 31) };
        Row("Dzień płatności w miesiącu:", _numDzien);
        _dtStart.ValueChanged += (_, _) => _numDzien.Value = _dtStart.Value.Day;

        var koniecPanel = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        _chkKoniec = new CheckBox { Text = "do", AutoSize = true, Checked = Result.DataKonca != null, Margin = new Padding(3, 6, 3, 3) };
        _dtKoniec = new DateTimePicker
        {
            Format = DateTimePickerFormat.Short,
            Width = 120,
            Value = Result.DataKonca ?? (zajecia ? KoniecRokuSzkolnego() : DateTime.Today.AddYears(1))
        };
        koniecPanel.Controls.Add(_chkKoniec);
        koniecPanel.Controls.Add(_dtKoniec);
        Row("Ostatnia płatność:", koniecPanel);
        _chkKoniec.CheckedChanged += (_, _) => UpdateState();

        _txtOdbiorca = new TextBox { Text = Result.Odbiorca };
        Row("Odbiorca:", _txtOdbiorca);
        _txtKonto = new TextBox { Text = Result.NrKonta, PlaceholderText = "nr rachunku do przelewu" };
        Row("Nr konta:", _txtKonto);

        _txtUwagi = new TextBox { Text = Result.Uwagi, Multiline = true, Height = 55, ScrollBars = ScrollBars.Vertical };
        Row("Uwagi:", _txtUwagi);

        _chkAktywne = new CheckBox { Text = "Aktywne (tworzy płatności w kolejnych miesiącach)", AutoSize = true, Checked = Result.Aktywne };
        Row("", _chkAktywne);

        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 10, 0, 0) };
        var ok = new Button { Text = "Zapisz", AutoSize = true };
        var cancel = new Button { Text = "Anuluj", DialogResult = DialogResult.Cancel, AutoSize = true };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(ok);
        t.Controls.Add(buttons);
        t.SetColumnSpan(buttons, 2);
        ok.Click += (_, _) => OnOk();

        AcceptButton = ok;
        CancelButton = cancel;
        Controls.Add(t);

        _cmbCykl.SelectedIndexChanged += (_, _) => UpdateState();
        UpdateState();
    }

    private static DateTime KoniecRokuSzkolnego()
    {
        var d = DateTime.Today;
        return new DateTime(d.Month >= 7 ? d.Year + 1 : d.Year, 6, 30);
    }

    private int Cykl => (_cmbCykl.SelectedItem as CyklItem)?.CoIle ?? 1;

    private void UpdateState()
    {
        bool jednorazowo = Cykl == 0;
        _txtMiesiace.Visible = _lblMiesiace.Visible = Cykl == Zobowiazanie.CyklWybraneMiesiace;
        _lblStart.Text = jednorazowo ? "Termin płatności:" : "Pierwsza płatność:";
        _numDzien.Enabled = !jednorazowo;
        _chkKoniec.Enabled = !jednorazowo;
        _dtKoniec.Enabled = !jednorazowo && _chkKoniec.Checked;
    }

    private void ManageChildren()
    {
        using var f = new ChildrenForm();
        f.ShowDialog(this);
        string? sel = (_cmbDziecko.SelectedItem as Dziecko)?.Id;
        var first = (Dziecko)_cmbDziecko.Items[0]!;
        _cmbDziecko.Items.Clear();
        _cmbDziecko.Items.Add(first);
        foreach (var d in Repo.GetDzieci()) _cmbDziecko.Items.Add(d);
        _cmbDziecko.SelectedIndex = Math.Max(0, _cmbDziecko.Items.Cast<Dziecko>().ToList().FindIndex(d => d.Id == sel));
    }

    private void OnOk()
    {
        if (string.IsNullOrWhiteSpace(_txtNazwa.Text))
        {
            Ui.Info(this, "Podaj nazwę.");
            _txtNazwa.Focus();
            return;
        }
        if (string.IsNullOrWhiteSpace(_cmbKat.Text))
        {
            Ui.Info(this, "Podaj kategorię.");
            return;
        }
        if (!_zajecia && _cmbKat.Text.Trim() == Ui.KatZajecia)
        {
            Ui.Info(this, "Zajęcia dzieci dodawaj w zakładce „Zajęcia dzieci”.");
            return;
        }
        var dziecko = _cmbDziecko.SelectedItem as Dziecko;
        if (_zajecia && (dziecko == null || dziecko.Id == "") &&
            !Ui.Confirm(this, "Nie wybrano dziecka. Zapisać mimo to?")) return;
        if (Cykl != 0 && _chkKoniec.Checked && _dtKoniec.Value.Date < _dtStart.Value.Date)
        {
            Ui.Info(this, "Data ostatniej płatności nie może być wcześniejsza niż pierwszej.");
            return;
        }

        var miesiace = new Zobowiazanie { Harmonogram = _txtMiesiace.Text }.WybraneMiesiace;
        if (Cykl == Zobowiazanie.CyklWybraneMiesiace && miesiace.Count == 0)
        {
            Ui.Info(this, "Podaj miesiące płatności, np. 3,5,9,11.");
            _txtMiesiace.Focus();
            return;
        }

        Result.Nazwa = _txtNazwa.Text.Trim();
        Result.Kategoria = _cmbKat.Text.Trim();
        Result.DzieckoId = dziecko is { Id.Length: > 0 } ? dziecko.Id : null;
        Result.Harmonogram = _txtHarm?.Text
            ?? (Cykl == Zobowiazanie.CyklWybraneMiesiace ? Zobowiazanie.MiesiaceTekst(miesiace) : "");
        Result.Miejsce = _txtMiejsce?.Text ?? _cmbLokalizacja?.Text.Trim() ?? Result.Miejsce;
        Result.Kwota = _numKwota.Value;
        Result.CoIleMiesiecy = Cykl;
        Result.DataStartu = _dtStart.Value.Date;
        Result.DzienPlatnosci = (int)_numDzien.Value;
        Result.DataKonca = Cykl != 0 && _chkKoniec.Checked ? _dtKoniec.Value.Date : null;
        Result.Odbiorca = _txtOdbiorca.Text;
        Result.NrKonta = _txtKonto.Text;
        Result.Uwagi = _txtUwagi.Text;
        Result.Aktywne = _chkAktywne.Checked;

        DialogResult = DialogResult.OK;
        Close();
    }
}
