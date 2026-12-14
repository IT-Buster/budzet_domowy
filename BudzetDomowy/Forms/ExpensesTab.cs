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
        var menuOp = new ContextMenuStrip();
        menuOp.Items.Add("Zmień kategorię...", null, (_, _) => ZmienKategorie());
        menuOp.Items.Add(new ToolStripSeparator());
        menuOp.Items.Add("Dodaj jako rachunek / zobowiązanie...", null, (_, _) => DodajZobowiazanie(false));
        menuOp.Items.Add("Dodaj jako zajęcia dziecka...", null, (_, _) => DodajZobowiazanie(true));
        menuOp.Items.Add("Przypisz do płatności z listy...", null, (_, _) => PrzypiszDoPlatnosci());
        var odlacz = menuOp.Items.Add("Odłącz od płatności", null, (_, _) => Odlacz());
        menuOp.Opening += (_, _) => odlacz.Enabled = (_gridOp.CurrentRow?.Tag as Operacja)?.PlatnoscId is not null;
        _gridOp.ContextMenuStrip = menuOp;
        // prawy przycisk zaznacza wiersz pod kursorem
        _gridOp.CellMouseDown += (_, e) =>
        {
            if (e.Button == MouseButtons.Right && e.RowIndex >= 0)
                _gridOp.CurrentCell = _gridOp.Rows[e.RowIndex].Cells[Math.Max(0, e.ColumnIndex)];
        };

        var split = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 340));
        split.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        split.Controls.Add(_gridKat, 0, 0);
        split.Controls.Add(_gridOp, 1, 0);

        var bottom = Ui.Bar(DockStyle.Bottom);
        bottom.Controls.Add(Ui.Btn("Zmień kategorię...", (_, _) => ZmienKategorie()));
        bottom.Controls.Add(Ui.Btn("➕ Jako rachunek...", (_, _) => DodajZobowiazanie(false)));
        bottom.Controls.Add(Ui.Btn("➕ Jako zajęcia...", (_, _) => DodajZobowiazanie(true)));
        bottom.Controls.Add(Ui.Btn("🔗 Przypisz do płatności...", (_, _) => PrzypiszDoPlatnosci()));
        _lblSummary = Ui.Lbl("", bold: true);
        bottom.Controls.Add(_lblSummary);

        var help = Ui.Bar(DockStyle.Bottom);
        help.Controls.Add(Ui.Lbl("Kliknięcie kategorii po lewej pokazuje tylko jej operacje. Podwójne kliknięcie operacji = zmiana kategorii, prawy przycisk = więcej opcji " +
                                 "(rachunek, zajęcia, przypisanie do płatności). " +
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

    private Operacja? Wybrana()
    {
        if (_gridOp.CurrentRow?.Tag is Operacja o) return o;
        Ui.Info(FindForm()!, "Najpierw zaznacz operację na liście.");
        return null;
    }

    private void PoZmianie()
    {
        RefreshData();
        Zaimportowano?.Invoke();
    }

    /// <summary>Nowy rachunek albo zajęcia z danymi z operacji; ta operacja od razu opłaca płatność z jej miesiąca.</summary>
    private void DodajZobowiazanie(bool zajecia)
    {
        if (Wybrana() is not Operacja o) return;
        if (o.Kwota > 0 && !Ui.Confirm(FindForm()!, "To jest wpływ, nie wydatek. Mimo to utworzyć z niego " + (zajecia ? "zajęcia?" : "rachunek?"))) return;
        if (o.PlatnoscId is not null && !Ui.Confirm(FindForm()!, "Ta operacja opłaca już inną płatność. Przenieść ją do nowej pozycji?")) return;
        try
        {
            using var f = new ObligationForm(RepoOperacje.NoweZobowiazanie(o, zajecia), zajecia, nowe: true);
            if (f.ShowDialog(FindForm()) != DialogResult.OK) return;
            Repo.SaveZobowiazanie(f.Result);
            RepoOperacje.PrzypiszDoZobowiazania(o, f.Result);
            PoZmianie();
            Ui.Info(FindForm()!, $"Dodano {(zajecia ? "zajęcia" : "rachunek")} „{f.Result.Nazwa}”.\n" +
                                 $"Płatność z {Ui.MonthName(o.DataOperacji.Year, o.DataOperacji.Month)} oznaczono jako opłaconą tą operacją.\n\n" +
                                 "Kolejne miesiące pojawią się w zakładce „Płatności miesiąca”, a następne wyciągi same je opłacą.");
        }
        catch (Exception ex) { Ui.Error(FindForm()!, ex); }
    }

    /// <summary>Wybór nieopłaconej płatności z listy, którą opłaca ta operacja.</summary>
    private void PrzypiszDoPlatnosci()
    {
        if (Wybrana() is not Operacja o) return;
        var lista = RepoOperacje.PlatnosciDoPrzypisania(o);
        if (lista.Count == 0)
        {
            Ui.Info(FindForm()!, "Nie ma nieopłaconych płatności z terminem w pobliżu tej operacji (±60 dni).\n" +
                                 "Możesz dodać nowy rachunek albo zajęcia z tej operacji.");
            return;
        }
        using var f = new Form
        {
            Text = "Przypisz operację do płatności", StartPosition = FormStartPosition.CenterParent, ShowInTaskbar = false,
            MinimizeBox = false, Size = new Size(760, 420), Padding = new Padding(10)
        };
        var g = Ui.Grid();
        Ui.Col(g, "Termin", 70);
        Ui.Col(g, "Nazwa", 200);
        Ui.Col(g, "Kwota", 80, right: true);
        Ui.Col(g, "Dziecko", 80);
        Ui.Col(g, "Kategoria", 110);
        foreach (var p in lista) g.Rows[g.Rows.Add(Ui.Date(p.Termin), p.Nazwa, Ui.Money(p.Kwota), p.DzieckoImie, p.Kategoria)].Tag = p;
        var top = Ui.Bar(DockStyle.Top);
        top.Controls.Add(Ui.Lbl($"{Ui.Date(o.DataOperacji)}   {Ui.Money(o.Kwota)}   {o.Opis}", bold: true));
        var bottom = Ui.Bar(DockStyle.Bottom);
        var ok = new Button { Text = "Przypisz", DialogResult = DialogResult.OK, AutoSize = true };
        bottom.Controls.Add(ok);
        bottom.Controls.Add(Ui.Lbl("Płatność zostanie oznaczona jako opłacona z datą i kwotą z wyciągu. Najbardziej pasujące są na górze."));
        g.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) f.DialogResult = DialogResult.OK; };
        f.Controls.Add(g);
        f.Controls.Add(top);
        f.Controls.Add(bottom);
        f.AcceptButton = ok;
        if (f.ShowDialog(FindForm()) != DialogResult.OK || g.CurrentRow?.Tag is not Platnosc wybrana) return;
        try
        {
            RepoOperacje.PrzypiszDoPlatnosci(o, wybrana);
            PoZmianie();
        }
        catch (Exception ex) { Ui.Error(FindForm()!, ex); }
    }

    private void Odlacz()
    {
        if (Wybrana() is not Operacja o || o.PlatnoscId is null) return;
        var p = RepoOperacje.OplacanaPlatnosc(o.PlatnoscId);
        if (!Ui.Confirm(FindForm()!, $"Odłączyć operację od płatności „{p?.Nazwa}” ({Ui.Date(p?.Termin)})?\nPłatność wróci do nieopłaconych.")) return;
        try
        {
            RepoOperacje.Odlacz(o);
            PoZmianie();
        }
        catch (Exception ex) { Ui.Error(FindForm()!, ex); }
    }
}
