using BudzetDomowy.Data;

namespace BudzetDomowy.Forms;

/// <summary>
/// Lista stałych zobowiązań. Ten sam panel obsługuje dwie zakładki:
/// „Rachunki i zobowiązania” (wszystko poza zajęciami) oraz „Zajęcia dzieci”.
/// </summary>
public class ObligationsTab : UserControl
{
    private readonly bool _zajecia;
    public bool Zajecia => _zajecia;
    private readonly DataGridView _grid;
    private readonly CheckBox _chkInactive;
    private readonly ComboBox? _cmbDziecko, _cmbLokalizacja;
    private const string WszystkieLok = "(wszystkie)", BezLok = "(bez lokalizacji)";
    private readonly Label _lblSummary;

    public ObligationsTab(bool zajecia)
    {
        _zajecia = zajecia;
        Dock = DockStyle.Fill;

        var top = Ui.Bar(DockStyle.Top);
        top.Controls.Add(Ui.Btn(zajecia ? "+ Dodaj zajęcia..." : "+ Dodaj zobowiązanie...", (_, _) => Add()));
        top.Controls.Add(Ui.Btn("✎ Edytuj...", (_, _) => Edit()));
        top.Controls.Add(Ui.Btn("✖ Usuń", (_, _) => Delete()));
        if (zajecia)
        {
            top.Controls.Add(Ui.Btn("Dzieci...", (_, _) => ManageChildren()));
            top.Controls.Add(Ui.Lbl("Dziecko:"));
            _cmbDziecko = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160, Margin = new Padding(3, 6, 3, 3) };
            _cmbDziecko.SelectedIndexChanged += (_, _) => RefreshData();
            top.Controls.Add(_cmbDziecko);
        }
        else
        {
            top.Controls.Add(Ui.Lbl("Lokalizacja:"));
            _cmbLokalizacja = Ui.Podpowiedz(new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 190, Margin = new Padding(3, 6, 3, 3) },
                "Pokaż tylko rachunki z wybranej lokalizacji (domu / mieszkania). Lokalizację ustawiasz w edycji rachunku.");
            _cmbLokalizacja.SelectedIndexChanged += (_, _) => RefreshData();
            top.Controls.Add(_cmbLokalizacja);
        }
        _chkInactive = new CheckBox { Text = "Pokaż nieaktywne", AutoSize = true, Margin = new Padding(15, 9, 3, 3) };
        _chkInactive.CheckedChanged += (_, _) => RefreshData();
        top.Controls.Add(_chkInactive);

        _grid = Ui.Grid();
        Ui.Col(_grid, "Nazwa", 150);
        if (zajecia)
        {
            Ui.Col(_grid, "Dziecko", 80);
            Ui.Col(_grid, "Kiedy (harmonogram)", 120);
            Ui.Col(_grid, "Miejsce", 100);
        }
        else
        {
            Ui.Col(_grid, "Kategoria", 110);
            Ui.Col(_grid, "Lokalizacja", 100);
            Ui.Col(_grid, "Dziecko", 60);
        }
        Ui.Col(_grid, "Kwota", 75, right: true);
        Ui.Col(_grid, "Cykl", 80);
        Ui.Col(_grid, "Dzień płatn.", 55, right: true);
        Ui.Col(_grid, "Od", 70);
        Ui.Col(_grid, "Do", 70);
        Ui.Col(_grid, "Odbiorca", 110);
        Ui.Col(_grid, "Nr konta", 140);
        Ui.Col(_grid, "Uwagi", 100);
        _grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) Edit(); };

        var bottom = Ui.Bar(DockStyle.Bottom);
        _lblSummary = Ui.Lbl("", bold: true);
        bottom.Controls.Add(_lblSummary);

        Controls.Add(_grid);
        Controls.Add(top);
        Controls.Add(bottom);
        _grid.BringToFront();

        if (zajecia) LoadChildrenFilter();
    }

    private Zobowiazanie? Selected => _grid.CurrentRow?.Tag as Zobowiazanie;

    private void LoadChildrenFilter()
    {
        if (_cmbDziecko == null) return;
        string? sel = (_cmbDziecko.SelectedItem as Dziecko)?.Id;
        _cmbDziecko.BeginUpdate();
        _cmbDziecko.Items.Clear();
        _cmbDziecko.Items.Add(new Dziecko { Id = "", Imie = "(wszystkie)" });
        foreach (var d in Repo.GetDzieci()) _cmbDziecko.Items.Add(d);
        _cmbDziecko.EndUpdate();
        int idx = _cmbDziecko.Items.Cast<Dziecko>().ToList().FindIndex(d => d.Id == sel);
        _cmbDziecko.SelectedIndex = idx >= 0 ? idx : 0;
    }

    public void RefreshData()
    {
        try
        {
            string? keepId = Selected?.Id;
            var dzieckoId = (_cmbDziecko?.SelectedItem as Dziecko)?.Id ?? "";
            string lok = Ui.WypelnijLokalizacje(_cmbLokalizacja, WszystkieLok, BezLok);

            var list = Repo.GetZobowiazania()
                .Where(z => (z.Kategoria == Ui.KatZajecia) == _zajecia)
                .Where(z => _chkInactive.Checked || z.Aktywne)
                .Where(z => dzieckoId == "" || z.DzieckoId == dzieckoId)
                .Where(z => lok == WszystkieLok || (lok == BezLok ? z.Lokalizacja.Length == 0 : z.Lokalizacja == lok))
                .ToList();

            _grid.Rows.Clear();
            foreach (var z in list)
            {
                var vals = new List<object>{ z.Nazwa };
                if (_zajecia) vals.AddRange(new object[] { z.DzieckoImie, z.Harmonogram, z.Miejsce });
                else vals.AddRange(new object[] { z.Kategoria, z.Lokalizacja, z.DzieckoImie });
                vals.AddRange(new object[]
                {
                    Ui.Money(z.Kwota),
                    z.CoIleMiesiecy == Zobowiazanie.CyklWybraneMiesiace ? $"Miesiące: {z.Harmonogram}" : Ui.Cykl(z.CoIleMiesiecy),
                    z.CoIleMiesiecy != 0 ? z.DzienPlatnosci.ToString() : "",
                    Ui.Date(z.DataStartu), Ui.Date(z.DataKonca), z.Odbiorca, z.NrKonta, z.Uwagi
                });
                int i = _grid.Rows.Add(vals.ToArray());
                var row = _grid.Rows[i];
                row.Tag = z;
                if (!z.Aktywne)
                {
                    row.DefaultCellStyle.BackColor = Ui.KolorNieaktywne;
                    row.DefaultCellStyle.ForeColor = Color.Gray;
                }
                if (z.Id == keepId) _grid.CurrentCell = row.Cells[0];
            }

            var aktywne = list.Where(z => z.Aktywne).ToList();
            decimal mies = aktywne.Sum(z => z.KosztMiesieczny);
            decimal coMiesiac = aktywne.Where(z => z.CoIleMiesiecy == 1).Sum(z => z.Kwota);
            string tekst = $"Aktywnych pozycji: {aktywne.Count}    Suma rachunków co miesiąc: {Ui.Money(coMiesiac)}    " +
                           $"Średnio miesięcznie (z kwartalnymi, rocznymi itd.): {Ui.Money(mies)}    Rocznie: {Ui.Money(mies * 12)}";
            // przy „wszystkich” lokalizacjach – także sumy dla każdej
            if (!_zajecia && lok == WszystkieLok && aktywne.Any(z => z.Lokalizacja.Length > 0))
                tekst += "\n" + string.Join("    ", aktywne.GroupBy(z => z.Lokalizacja.Length > 0 ? z.Lokalizacja : BezLok)
                    .OrderBy(g => g.Key == BezLok).ThenBy(g => g.Key)
                    .Select(g => $"{g.Key}: {Ui.Money(g.Sum(z => z.KosztMiesieczny))}/mies."));
            _lblSummary.Text = tekst;
        }
        catch (Exception ex) { Ui.Error(this, ex); }
    }

    private void Add()
    {
        using var f = new ObligationForm(null, _zajecia);
        if (f.ShowDialog(this) == DialogResult.OK) Save(f.Result);
    }

    private void Edit()
    {
        var z = Selected;
        if (z == null) return;
        using var f = new ObligationForm(z, _zajecia);
        if (f.ShowDialog(this) == DialogResult.OK) Save(f.Result);
    }

    private void Save(Zobowiazanie z)
    {
        try { Repo.SaveZobowiazanie(z); }
        catch (Exception ex) { Ui.Error(this, ex); }
        RefreshData();
    }

    private void Delete()
    {
        var z = Selected;
        if (z == null) return;
        try
        {
            int paid = Repo.CountPaid(z.Id);
            if (paid > 0)
            {
                var r = MessageBox.Show(this,
                    $"„{z.Nazwa}” ma {paid} opłaconych płatności w historii.\n\n" +
                    "TAK – usuń całkowicie (razem z historią płatności)\n" +
                    "NIE – tylko oznacz jako nieaktywne (historia zostaje, nowe płatności nie będą tworzone)\n" +
                    "ANULUJ – nic nie rób",
                    "Usuwanie", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                if (r == DialogResult.Cancel) return;
                if (r == DialogResult.No)
                {
                    var c = z.Clone();
                    c.Aktywne = false;
                    Repo.SaveZobowiazanie(c);
                    RefreshData();
                    return;
                }
            }
            else if (!Ui.Confirm(this, $"Usunąć „{z.Nazwa}”?")) return;

            Repo.DeleteZobowiazanie(z.Id);
        }
        catch (Exception ex) { Ui.Error(this, ex); }
        RefreshData();
    }

    private void ManageChildren()
    {
        using var f = new ChildrenForm();
        f.ShowDialog(this);
        LoadChildrenFilter();
        RefreshData();
    }
}
