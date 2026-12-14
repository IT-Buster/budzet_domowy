using BudzetDomowy.Data;

namespace BudzetDomowy.Forms;

/// <summary>Zakładka z listą płatności w wybranym miesiącu (lub wszystkimi nieopłaconymi).</summary>
public class PaymentsTab : UserControl
{
    private int _ym = Repo.CurrentYm;
    private readonly Label _lblMonth;
    private readonly Label _lblSummary;
    private readonly Label _lblZalegle;
    private readonly CheckBox _chkAll;
    private readonly Button _btnPrev, _btnNext, _btnToday;
    private readonly DataGridView _grid;
    private readonly ComboBox _cmbLokalizacja;
    private const string WszystkieLok = "(wszystkie)", BezLok = "(bez lokalizacji)";

    public PaymentsTab()
    {
        Dock = DockStyle.Fill;

        // --- górny pasek: nawigacja po miesiącach
        var top = Ui.Bar(DockStyle.Top);
        _btnPrev = Ui.Btn("◀ Poprzedni", (_, _) => MoveMonth(-1));
        _lblMonth = new Label
        {
            AutoSize = false,
            Size = new Size(230, 30),
            TextAlign = ContentAlignment.MiddleCenter,
            Font = new Font(Control.DefaultFont.FontFamily, 13f, FontStyle.Bold)
        };
        _btnNext = Ui.Btn("Następny ▶", (_, _) => MoveMonth(1));
        _btnToday = Ui.Btn("Bieżący miesiąc", (_, _) => { _ym = Repo.CurrentYm; RefreshData(); });
        _chkAll = new CheckBox { Text = "Pokaż wszystkie nieopłacone (z każdego miesiąca)", AutoSize = true, Margin = new Padding(20, 9, 3, 3) };
        _chkAll.CheckedChanged += (_, _) => RefreshData();
        top.Controls.AddRange(new Control[] { _btnPrev, _lblMonth, _btnNext, _btnToday, _chkAll });
        top.Controls.Add(Ui.Lbl("Lokalizacja:"));
        _cmbLokalizacja = Ui.Podpowiedz(new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 190, Margin = new Padding(3, 6, 3, 3) },
            "Pokaż tylko płatności rachunków z wybranej lokalizacji (domu / mieszkania).");
        _cmbLokalizacja.SelectedIndexChanged += (_, _) => RefreshData();
        top.Controls.Add(_cmbLokalizacja);
        Ui.Podpowiedz(_chkAll, "Zamiast jednego miesiąca pokaż wszystkie nieopłacone płatności, także zaległe z poprzednich miesięcy.");

        // --- lista
        _grid = Ui.Grid();
        Ui.Col(_grid, "Status", 95);
        Ui.Col(_grid, "Nazwa", 150);
        Ui.Col(_grid, "Kategoria", 110);
        Ui.Col(_grid, "Lokalizacja", 100);
        Ui.Col(_grid, "Dziecko", 70);
        Ui.Col(_grid, "Termin", 75);
        Ui.Col(_grid, "Kwota", 80, right: true);
        Ui.Col(_grid, "Zapłacono", 75);
        Ui.Col(_grid, "Odbiorca", 110);
        Ui.Col(_grid, "Nr konta", 150);
        Ui.Col(_grid, "Uwagi", 100);
        _grid.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) Pay(); };
        _grid.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Space) { Pay(); e.Handled = true; }
        };

        // --- dolny pasek: akcje i podsumowanie
        var bottom = Ui.Bar(DockStyle.Bottom);
        bottom.Controls.Add(Ui.Btn("✔ Opłać...", (_, _) => Pay()));
        bottom.Controls.Add(Ui.Btn("↺ Cofnij opłacenie", (_, _) => Undo()));
        bottom.Controls.Add(Ui.Btn("✎ Edytuj pozycję...", (_, _) => EditPayment()));
        bottom.Controls.Add(Ui.Btn("Kopiuj nr konta", (_, _) => CopyAccount()));
        bottom.Controls.Add(Ui.Btn("Usuń pozycję z miesiąca", (_, _) => DeletePayment()));
        bottom.Controls.Add(Ui.Btn("🔎 Wykryj zapłacone z wyciągów...", (_, _) => { if (ImportForm.WykryjZaplacone(FindForm()!)) RefreshData(); }));

        var summary = Ui.Bar(DockStyle.Bottom);
        _lblSummary = Ui.Lbl("", bold: true);
        _lblZalegle = Ui.Lbl("");
        _lblZalegle.ForeColor = Color.DarkRed;
        _lblZalegle.Font = new Font(Control.DefaultFont, FontStyle.Bold);
        summary.Controls.Add(_lblSummary);
        summary.Controls.Add(_lblZalegle);

        var legend = Ui.Bar(DockStyle.Bottom);
        legend.Controls.Add(Legend("opłacone", Ui.KolorOplacone));
        legend.Controls.Add(Legend("po terminie", Ui.KolorPoTerminie));
        legend.Controls.Add(Legend("termin w ciągu 3 dni", Ui.KolorWkrotce));
        legend.Controls.Add(Ui.Lbl("Podwójne kliknięcie lub spacja = opłać."));

        Controls.Add(_grid);
        Controls.Add(top);
        Controls.Add(legend);
        Controls.Add(summary);
        Controls.Add(bottom);
        _grid.BringToFront();
    }

    private static Label Legend(string text, Color c) => new()
    {
        Text = "  " + text + "  ",
        AutoSize = true,
        BackColor = c,
        BorderStyle = BorderStyle.FixedSingle,
        Margin = new Padding(6, 6, 6, 3),
        Padding = new Padding(2)
    };

    private void MoveMonth(int delta)
    {
        _ym += delta;
        RefreshData();
    }

    private Platnosc? Selected => _grid.CurrentRow?.Tag as Platnosc;

    public void RefreshData()
    {
        try
        {
            Repo.EnsureGenerated(_ym); // planowanie przyszłych miesięcy
            string? keepId = Selected?.Id;
            var (rok, mies) = Repo.FromYm(_ym);
            bool all = _chkAll.Checked;
            string lok = Ui.WypelnijLokalizacje(_cmbLokalizacja, WszystkieLok, BezLok);
            var list = (all ? Repo.GetNieoplacone() : Repo.GetPlatnosciMiesiaca(rok, mies))
                .Where(p => lok == WszystkieLok || (lok == BezLok ? p.Lokalizacja.Length == 0 : p.Lokalizacja == lok))
                .ToList();

            _btnPrev.Enabled = _btnNext.Enabled = _btnToday.Enabled = !all;
            _lblMonth.Text = all ? "Nieopłacone" : Ui.MonthName(rok, mies);

            _grid.Rows.Clear();
            foreach (var p in list)
            {
                string status = p.Oplacone ? "Opłacone"
                    : p.PoTerminie ? $"PO TERMINIE ({(DateTime.Today - p.Termin.Date).Days} dni)"
                    : p.Wkrotce ? (p.Termin.Date == DateTime.Today ? "Termin DZIŚ" : "Wkrótce termin")
                    : "Do zapłaty";

                int i = _grid.Rows.Add(status, p.Nazwa, p.Kategoria, p.Lokalizacja, p.DzieckoImie, Ui.Date(p.Termin),
                    Ui.Money(p.Kwota), Ui.Date(p.DataZaplaty), p.Odbiorca, p.NrKonta, p.Uwagi);
                var row = _grid.Rows[i];
                row.Tag = p;
                if (p.Oplacone) row.DefaultCellStyle.BackColor = Ui.KolorOplacone;
                else if (p.PoTerminie)
                {
                    row.DefaultCellStyle.BackColor = Ui.KolorPoTerminie;
                    row.Cells[0].Style.Font = new Font(_grid.Font, FontStyle.Bold);
                }
                else if (p.Wkrotce) row.DefaultCellStyle.BackColor = Ui.KolorWkrotce;

                if (p.Id == keepId) _grid.CurrentCell = row.Cells[1];
            }
            if (keepId == null) _grid.ClearSelection();

            decimal razem = list.Sum(p => p.Kwota);
            decimal oplacone = list.Where(p => p.Oplacone).Sum(p => p.Kwota);
            _lblSummary.Text = all
                ? $"Pozycji: {list.Count}    Razem do zapłaty: {Ui.Money(razem)}"
                : $"Razem w miesiącu: {Ui.Money(razem)}    Opłacone: {Ui.Money(oplacone)}    " +
                  $"Pozostało: {Ui.Money(razem - oplacone)}    ({list.Count(p => p.Oplacone)}/{list.Count} pozycji)";

            var (n, suma) = Repo.GetZalegle();
            _lblZalegle.Text = n > 0 ? $"⚠ Zaległości (wszystkie miesiące): {n} poz. na {Ui.Money(suma)}" : "Brak zaległości ✔";
            _lblZalegle.ForeColor = n > 0 ? Color.DarkRed : Color.DarkGreen;
        }
        catch (Exception ex) { Ui.Error(this, ex); }
    }

    private void Pay()
    {
        var p = Selected;
        if (p == null) return;
        if (p.Oplacone) { EditPayment(); return; }
        using var f = new PaymentForm(p, markAsPaid: true);
        if (f.ShowDialog(this) == DialogResult.OK) Save(f.Result);
    }

    private void EditPayment()
    {
        var p = Selected;
        if (p == null) return;
        using var f = new PaymentForm(p, markAsPaid: false);
        if (f.ShowDialog(this) == DialogResult.OK) Save(f.Result);
    }

    private void Undo()
    {
        var p = Selected;
        if (p == null || !p.Oplacone) return;
        var c = p.Clone();
        c.Oplacone = false;
        c.DataZaplaty = null;
        Save(c);
    }

    private void Save(Platnosc p)
    {
        try { Repo.UpdatePlatnosc(p); }
        catch (Exception ex) { Ui.Error(this, ex); }
        RefreshData();
    }

    private void CopyAccount()
    {
        var p = Selected;
        if (p == null) return;
        if (string.IsNullOrWhiteSpace(p.NrKonta))
        {
            Ui.Info(this, "To zobowiązanie nie ma wpisanego numeru konta.");
            return;
        }
        Clipboard.SetText(p.NrKonta);
    }

    private void DeletePayment()
    {
        var p = Selected;
        if (p == null) return;
        if (!Ui.Confirm(this, $"Usunąć pozycję „{p.Nazwa}” z miesiąca {Ui.MonthName(p.Rok, p.Miesiac)}?\n\n" +
                              "Samo zobowiązanie pozostanie, zniknie tylko ta jedna płatność " +
                              "(np. gdy w tym miesiącu opłata nie obowiązuje).")) return;
        try { Repo.DeletePlatnosc(p.Id); }
        catch (Exception ex) { Ui.Error(this, ex); }
        RefreshData();
    }
}
