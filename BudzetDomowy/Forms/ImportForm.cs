using BudzetDomowy.Bank;
using BudzetDomowy.Data;

namespace BudzetDomowy.Forms;

/// <summary>
/// Import wyciągu: podsumowanie pliku i lista propozycji opłacenia płatności z listy rachunków.
/// Pewne dopasowania są zaznaczone od razu, pozostałe czekają na decyzję.
/// </summary>
public class ImportForm : Form
{
    private readonly List<Operacja> _nowe;
    private readonly List<Propozycja> _propozycje;
    private readonly DataGridView _grid;

    public RepoOperacje.WynikImportu? Wynik { get; private set; }

    /// <summary>Pyta o plik, wczytuje go i pokazuje okno. Zwraca wynik albo null (anulowano / błąd).</summary>
    public static RepoOperacje.WynikImportu? Uruchom(IWin32Window owner)
    {
        using var dlg = new OpenFileDialog
        {
            Title = "Wybierz historię rachunku (CSV z VeloBanku albo mBanku)",
            Filter = "Historia rachunku (*.csv)|*.csv|Wszystkie pliki (*.*)|*.*",
            Multiselect = true,
        };
        if (dlg.ShowDialog(owner) != DialogResult.OK) return null;

        RepoOperacje.WynikImportu? suma = null;
        foreach (var plik in dlg.FileNames)
        {
            Wyciag w;
            try { w = Wyciag.Wczytaj(File.ReadAllBytes(plik)); }
            catch (Exception ex)
            {
                Ui.Info(owner, $"Nie udało się wczytać pliku {Path.GetFileName(plik)}:\n\n{ex.Message}");
                continue;
            }

            var (nowe, propozycje) = RepoOperacje.Przygotuj(w);
            if (nowe.Count == 0)
            {
                Ui.Info(owner, $"{Path.GetFileName(plik)}: wszystkie operacje z tego pliku ({w.Operacje.Count}) są już w programie.");
                continue;
            }

            using var f = new ImportForm(Path.GetFileName(plik), w, nowe, propozycje);
            if (f.ShowDialog(owner) != DialogResult.OK || f.Wynik is null) continue;
            suma = suma is null ? f.Wynik : new(suma.Dodane + f.Wynik.Dodane, suma.Pominiete + f.Wynik.Pominiete, suma.Oplacone + f.Wynik.Oplacone);
        }
        return suma;
    }

    /// <summary>
    /// Szuka w już wczytanych wyciągach przelewów opłacających nieopłacone płatności i pokazuje je do zatwierdzenia.
    /// Zwraca true, jeśli coś oznaczono jako opłacone.
    /// </summary>
    public static bool WykryjZaplacone(IWin32Window owner)
    {
        try
        {
            var prop = RepoOperacje.ZnajdzZaplacone();
            if (prop.Count == 0)
            {
                Ui.Info(owner, "W wyciągach z ostatnich 4 miesięcy nie ma przelewów pasujących do nieopłaconych płatności.\n\n" +
                               "Wczytaj nowszy wyciąg (zakładka Wydatki) albo poczekaj na automatyczny import.");
                return false;
            }
            using var f = new ImportForm(prop);
            if (f.ShowDialog(owner) != DialogResult.OK) return false;
            Ui.Info(owner, $"Oznaczono jako opłacone: {f._oznaczone}");
            return f._oznaczone > 0;
        }
        catch (Exception ex) { Ui.Error(owner, ex); return false; }
    }

    private readonly bool _tylkoWykrywanie;
    private int _oznaczone;

    private ImportForm(List<Propozycja> propozycje) : this("", null, new List<Operacja>(), propozycje) { }

    private ImportForm(string plik, Wyciag? w, List<Operacja> nowe, List<Propozycja> propozycje)
    {
        _nowe = nowe;
        _propozycje = propozycje;
        _tylkoWykrywanie = w is null;

        Text = _tylkoWykrywanie ? "Wykryj zapłacone z wyciągów" : "Import wyciągu – " + plik;
        Icon = Ui.Ikona;
        Size = new Size(1100, 620);
        MinimumSize = new Size(800, 400);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        Font = new Font("Segoe UI", 9.5f);

        var info = Ui.Bar(DockStyle.Top);
        info.FlowDirection = FlowDirection.TopDown;
        decimal wyd = nowe.Where(o => o.Kwota < 0 && o.Kategoria != Slowniki.KatPrzelewWlasny).Sum(o => o.Kwota);
        decimal wpl = nowe.Where(o => o.Kwota > 0).Sum(o => o.Kwota);
        if (w is null)
            info.Controls.Add(Ui.Lbl("Przelewy z wczytanych wyciągów (ostatnie 4 miesiące), które wyglądają na opłacenie płatności z listy. " +
                                     "Zaznaczone zostaną oznaczone jako opłacone, z datą i kwotą z wyciągu:", bold: true));
        else
        {
            info.Controls.Add(Ui.Lbl($"{w.Bank}, rachunek …{Ostatnie(w.Rachunek)}: {w.Operacje.Count} operacji od {Ui.Date(w.Od)} do {Ui.Date(w.Do)}", bold: true));
            info.Controls.Add(Ui.Lbl($"Nowe operacje do dodania w zakładce „Wydatki”: {nowe.Count} (wydatki {Ui.Money(-wyd)}, wpływy {Ui.Money(wpl)})" +
                                     (w.Operacje.Count > nowe.Count ? $"; już wczytane wcześniej: {w.Operacje.Count - nowe.Count}" : "") +
                                     (w.Pominiete > 0 ? $"; niezaksięgowane, pominięte: {w.Pominiete}" : "")));
        }
        if (w is not null) info.Controls.Add(Ui.Lbl(propozycje.Count == 0
            ? "Nie znaleziono przelewów pasujących do nieopłaconych płatności z listy rachunków."
            : $"Te operacje wyglądają na opłacenie płatności z listy rachunków ({propozycje.Count}). Zaznaczone zostaną oznaczone jako opłacone, z datą i kwotą z wyciągu:"));

        _grid = Ui.Grid();
        _grid.ReadOnly = false;
        _grid.SelectionMode = DataGridViewSelectionMode.CellSelect;
        _grid.Columns.Add(new DataGridViewCheckBoxColumn { HeaderText = "Opłać", AutoSizeMode = DataGridViewAutoSizeColumnMode.ColumnHeader });
        foreach (var (h, wgt, right, auto) in new[]
                 {
                     ("Pewność", 0f, false, true), ("Data", 0f, false, true), ("Kwota z wyciągu", 0f, true, true), ("Operacja", 200f, false, false),
                     ("Płatność z listy", 130f, false, false), ("Miesiąc", 0f, false, true), ("Kwota planowana", 0f, true, true), ("Zgadza się", 130f, false, false)
                 })
        {
            var c = Ui.Col(_grid, h, auto ? 100 : wgt, right);
            c.ReadOnly = true;
            if (auto) c.AutoSizeMode = DataGridViewAutoSizeColumnMode.AllCells;
        }

        foreach (var p in propozycje)
        {
            int i = _grid.Rows.Add(p.Zatwierdzona, p.Pewna ? "pewne" : "do sprawdzenia", Ui.Date(p.Operacja.DataOperacji),
                Ui.Money(-p.Operacja.Kwota), p.Operacja.Opis, p.Platnosc.Nazwa, Ui.MonthName(p.Platnosc.Rok, p.Platnosc.Miesiac),
                Ui.Money(p.Platnosc.Kwota), p.Powod);
            _grid.Rows[i].Tag = p;
            if (!p.Pewna) _grid.Rows[i].DefaultCellStyle.BackColor = Ui.KolorWkrotce;
        }
        _grid.CurrentCellDirtyStateChanged += (_, _) => { if (_grid.IsCurrentCellDirty) _grid.CommitEdit(DataGridViewDataErrorContexts.Commit); };

        var buttons = Ui.Bar(DockStyle.Bottom);
        buttons.FlowDirection = FlowDirection.RightToLeft;
        var ok = new Button { Text = w is null ? "Oznacz zaznaczone jako opłacone" : $"Importuj {nowe.Count} operacji", AutoSize = true, Padding = new Padding(8, 3, 8, 3) };
        var cancel = new Button { Text = "Anuluj", DialogResult = DialogResult.Cancel, AutoSize = true, Padding = new Padding(8, 3, 8, 3) };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(ok);
        if (propozycje.Count > 0)
        {
            buttons.Controls.Add(Ui.Btn("Odznacz wszystkie", (_, _) => Zaznacz(false)));
            buttons.Controls.Add(Ui.Btn("Zaznacz wszystkie", (_, _) => Zaznacz(true)));
        }
        ok.Click += (_, _) => Zapisz();
        CancelButton = cancel;

        Controls.Add(_grid);
        Controls.Add(info);
        Controls.Add(buttons);
        _grid.BringToFront();
    }

    private void Zaznacz(bool v)
    {
        foreach (DataGridViewRow r in _grid.Rows) r.Cells[0].Value = v;
    }

    private void Zapisz()
    {
        try
        {
            foreach (DataGridViewRow r in _grid.Rows)
                if (r.Tag is Propozycja p) p.Zatwierdzona = r.Cells[0].Value is true;
            if (_tylkoWykrywanie) _oznaczone = RepoOperacje.ZapiszZaplacone(_propozycje);
            else Wynik = RepoOperacje.Importuj(_nowe, _propozycje);
            DialogResult = DialogResult.OK;
        }
        catch (Exception ex) { Ui.Error(this, ex); }
    }

    private static string Ostatnie(string konto) => konto.Length > 4 ? konto[^4..] : konto;
}
