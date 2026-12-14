using BudzetDomowy.Data;

namespace BudzetDomowy.Forms;

/// <summary>Zakładka „Wydatki”: wszystkie operacje z wyciągów w miesiącu, sumy wg kategorii, zmiana kategorii.</summary>
public class ExpensesTab : UserControl
{
    private int _ym = Repo.CurrentYm;
    private bool _pierwszyRaz = true;
    private string? _kategoria;
    private readonly Label _lblMonth, _lblSummary;
    private readonly DataGridView _gridKat, _gridOp;

    /// <summary>Wywoływane po imporcie (żeby odświeżyć inne zakładki – płatności mogły zostać opłacone).</summary>
    public event Action? Zaimportowano;

    public ExpensesTab()
    {
        Dock = DockStyle.Fill;

        var top = Ui.Bar(DockStyle.Top);
        _lblMonth = new Label { AutoSize = false, Size = new Size(230, 30), TextAlign = ContentAlignment.MiddleCenter, Font = new Font(Control.DefaultFont.FontFamily, 13f, FontStyle.Bold) };
        top.Controls.Add(Ui.Btn("◀ Poprzedni", (_, _) => { _ym--; _kategoria = null; RefreshData(); }));
        top.Controls.Add(_lblMonth);
        top.Controls.Add(Ui.Btn("Następny ▶", (_, _) => { _ym++; _kategoria = null; RefreshData(); }));
        top.Controls.Add(Ui.Btn("Bieżący miesiąc", (_, _) => { _ym = Repo.CurrentYm; _kategoria = null; RefreshData(); }));
        top.Controls.Add(Ui.Btn("📥 Importuj wyciąg z banku...", (_, _) => Importuj()));

        // lewa część: kategorie
        _gridKat = Ui.Grid();
        Ui.Col(_gridKat, "Kategoria", 150);
        Ui.Col(_gridKat, "Kwota", 90, right: true);
        Ui.Col(_gridKat, "Liczba", 50, right: true);
        _gridKat.CellClick += (_, e) =>
        {
            if (e.RowIndex < 0) return;
            string? k = _gridKat.Rows[e.RowIndex].Tag as string;
            _kategoria = k == _kategoria ? null : k;
            OdswiezOperacje();
        };

        // prawa część: operacje
        _gridOp = Ui.Grid();
        Ui.Col(_gridOp, "Data", 70).AutoSizeMode = DataGridViewAutoSizeColumnMode.AllCells;
        Ui.Col(_gridOp, "Kwota", 80, right: true).AutoSizeMode = DataGridViewAutoSizeColumnMode.AllCells;
        Ui.Col(_gridOp, "Opis", 230);
        Ui.Col(_gridOp, "Kategoria", 120);
        Ui.Col(_gridOp, "Rodzaj", 120);
        Ui.Col(_gridOp, "Bank", 70);
        Ui.Col(_gridOp, "Opłaca rachunek", 60);
        _gridOp.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) ZmienKategorie(); };

        var split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 340));
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        split.Controls.Add(_gridKat, 0, 0);
        split.Controls.Add(_gridOp, 1, 0);

        var bottom = Ui.Bar(DockStyle.Bottom);
        bottom.Controls.Add(Ui.Btn("Zmień kategorię...", (_, _) => ZmienKategorie()));
        _lblSummary = Ui.Lbl("", bold: true);
        bottom.Controls.Add(_lblSummary);

        var help = Ui.Bar(DockStyle.Bottom);
        help.Controls.Add(Ui.Lbl("Kliknięcie kategorii po lewej pokazuje tylko jej operacje. Podwójne kliknięcie operacji = zmiana kategorii. " +
                                 "Przelewy własne (między swoimi kontami) nie liczą się do wydatków ani wpływów."));

        Controls.Add(split);
        Controls.Add(top);
        Controls.Add(help);
        Controls.Add(bottom);
        split.BringToFront();
    }

    public void RefreshData()
    {
        try
        {
            if (_pierwszyRaz && RepoOperacje.OstatniMiesiac() is (int r0, int m0))
                _ym = Math.Min(Repo.CurrentYm, Repo.Ym(r0, m0));
            _pierwszyRaz = false;

            var (rok, mies) = Repo.FromYm(_ym);
            _lblMonth.Text = Ui.MonthName(rok, mies);

            var sumy = RepoOperacje.GetSumyKategorii(rok, mies);
            _gridKat.Rows.Clear();
            foreach (var s in sumy)
            {
                int i = _gridKat.Rows.Add(s.Kategoria, Ui.Money(s.Suma), s.Liczba);
                _gridKat.Rows[i].Tag = s.Kategoria;
                if (s.Suma > 0) _gridKat.Rows[i].DefaultCellStyle.ForeColor = Color.DarkGreen;
                if (s.Kategoria == Slowniki.KatPrzelewWlasny) _gridKat.Rows[i].DefaultCellStyle.ForeColor = Color.Gray;
            }

            var liczone = sumy.Where(s => s.Kategoria != Slowniki.KatPrzelewWlasny).ToList();
            decimal wydatki = -liczone.Where(s => s.Suma < 0).Sum(s => s.Suma);
            decimal wplywy = liczone.Where(s => s.Suma > 0).Sum(s => s.Suma);
            _lblSummary.Text = sumy.Count == 0
                ? "Brak operacji w tym miesiącu – zaimportuj wyciąg z banku."
                : $"Wydatki: {Ui.Money(wydatki)}   •   Wpływy: {Ui.Money(wplywy)}   •   Bilans: {Ui.Money(wplywy - wydatki)}";
            OdswiezOperacje();
        }
        catch (Exception ex) { Ui.Error(this, ex); }
    }

    private void OdswiezOperacje()
    {
        var (rok, mies) = Repo.FromYm(_ym);
        _gridOp.Rows.Clear();
        foreach (var o in RepoOperacje.GetOperacje(rok, mies, _kategoria))
        {
            int i = _gridOp.Rows.Add(Ui.Date(o.DataOperacji), Ui.Money(o.Kwota), o.Opis, o.Kategoria, o.Rodzaj, o.Bank, o.PlatnoscId is null ? "" : "✔");
            _gridOp.Rows[i].Tag = o;
            if (o.Kwota > 0) _gridOp.Rows[i].DefaultCellStyle.ForeColor = Color.DarkGreen;
            if (o.PlatnoscId is not null) _gridOp.Rows[i].DefaultCellStyle.BackColor = Ui.KolorOplacone;
        }
        foreach (DataGridViewRow r in _gridKat.Rows)
            r.DefaultCellStyle.Font = (r.Tag as string) == _kategoria ? new Font(_gridKat.Font, FontStyle.Bold) : _gridKat.Font;
        _gridOp.ClearSelection();
    }

    private void Importuj()
    {
        var wynik = ImportForm.Uruchom(FindForm()!);
        if (wynik is null) return;
        _pierwszyRaz = true;
        RefreshData();
        Zaimportowano?.Invoke();
        Ui.Info(FindForm()!, $"Dodano operacji: {wynik.Dodane}" +
                             (wynik.Oplacone > 0 ? $"\nOznaczono jako opłacone płatności z listy rachunków: {wynik.Oplacone}" : "") +
                             "\n\nZmiany zostaną wysłane na serwer przy najbliższej synchronizacji.");
    }

    private void ZmienKategorie()
    {
        if (_gridOp.CurrentRow?.Tag is not Operacja o) return;
        using var f = new Form
        {
            Text = "Kategoria operacji", FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent,
            MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Padding = new Padding(12)
        };
        var panel = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, Dock = DockStyle.Fill };
        panel.Controls.Add(Ui.Lbl($"{Ui.Date(o.DataOperacji)}  {Ui.Money(o.Kwota)}  {o.Opis}", bold: true));
        var cmb = new ComboBox { Width = 320, DropDownStyle = ComboBoxStyle.DropDown, Text = o.Kategoria };
        cmb.Items.AddRange(RepoOperacje.Kategorie().Cast<object>().ToArray());
        panel.Controls.Add(Ui.Lbl("Kategoria (możesz wpisać własną):"));
        panel.Controls.Add(cmb);
        var ok = new Button { Text = "Zapisz", DialogResult = DialogResult.OK, AutoSize = true };
        panel.Controls.Add(ok);
        f.Controls.Add(panel);
        f.AcceptButton = ok;
        if (f.ShowDialog(FindForm()) != DialogResult.OK || string.IsNullOrWhiteSpace(cmb.Text)) return;
        RepoOperacje.SetKategoria(o.Id, cmb.Text);
        RefreshData();
    }
}
