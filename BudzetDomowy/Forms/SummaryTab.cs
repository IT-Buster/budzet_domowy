using System.Globalization;
using BudzetDomowy.Data;

namespace BudzetDomowy.Forms;

/// <summary>Zestawienie roczne: kategorie (lub dzieci) × miesiące.</summary>
public class SummaryTab : UserControl
{
    private readonly NumericUpDown _numRok;
    private readonly ComboBox _cmbGrupa, _cmbWartosc;
    private readonly DataGridView _grid;

    public SummaryTab()
    {
        Dock = DockStyle.Fill;

        var top = Ui.Bar(DockStyle.Top);
        top.Controls.Add(Ui.Lbl("Rok:"));
        _numRok = new NumericUpDown { Minimum = 2000, Maximum = 2100, Value = DateTime.Today.Year, Width = 70, Margin = new Padding(3, 6, 3, 3) };
        top.Controls.Add(_numRok);
        top.Controls.Add(Ui.Lbl("Grupuj wg:"));
        _cmbGrupa = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 170, Margin = new Padding(3, 6, 3, 3) };
        _cmbGrupa.Items.AddRange(new object[] { "kategorii", "dziecka (zajęcia i opłaty dzieci)" });
        _cmbGrupa.SelectedIndex = 0;
        top.Controls.Add(_cmbGrupa);
        top.Controls.Add(Ui.Lbl("Pokaż:"));
        _cmbWartosc = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200, Margin = new Padding(3, 6, 3, 3) };
        _cmbWartosc.Items.AddRange(new object[] { "kwoty zaplanowane", "kwoty zapłacone", "pozostało do zapłaty" });
        _cmbWartosc.SelectedIndex = 0;
        top.Controls.Add(_cmbWartosc);

        _numRok.ValueChanged += (_, _) => RefreshData();
        _cmbGrupa.SelectedIndexChanged += (_, _) => RefreshData();
        _cmbWartosc.SelectedIndexChanged += (_, _) => RefreshData();

        _grid = Ui.Grid();
        _grid.SelectionMode = DataGridViewSelectionMode.CellSelect;
        Ui.Col(_grid, "", 160);
        for (int m = 1; m <= 12; m++)
            Ui.Col(_grid, CultureInfo.CurrentCulture.DateTimeFormat.AbbreviatedMonthNames[m - 1], 60, right: true);
        Ui.Col(_grid, "Razem", 80, right: true).DefaultCellStyle.Font = new Font(_grid.Font, FontStyle.Bold);

        var info = Ui.Bar(DockStyle.Bottom);
        info.Controls.Add(Ui.Lbl("Zestawienie obejmuje płatności wygenerowane przez program (od pierwszego uruchomienia oraz zaplanowane na przyszłość)."));

        Controls.Add(_grid);
        Controls.Add(top);
        Controls.Add(info);
        _grid.BringToFront();
    }

    public void RefreshData()
    {
        try
        {
            int rok = (int)_numRok.Value;
            var dane = Repo.GetPodsumowanieRoku(rok, _cmbGrupa.SelectedIndex == 1);
            Func<PodsumowanieWiersz, decimal> val = _cmbWartosc.SelectedIndex switch
            {
                1 => w => w.Zaplacone,
                2 => w => w.Zaplanowane - w.Zaplacone,
                _ => w => w.Zaplanowane
            };

            _grid.Columns[0].HeaderText = _cmbGrupa.SelectedIndex == 1 ? "Dziecko" : "Kategoria";
            _grid.Rows.Clear();
            var sumy = new decimal[13];
            foreach (var g in dane.GroupBy(w => w.Grupa))
            {
                var row = new object[14];
                row[0] = g.Key;
                decimal razem = 0;
                for (int m = 1; m <= 12; m++)
                {
                    decimal v = g.Where(w => w.Miesiac == m).Sum(val);
                    row[m] = v == 0 ? "" : v.ToString("N2");
                    sumy[m] += v;
                    razem += v;
                }
                row[13] = razem.ToString("N2");
                _grid.Rows.Add(row);
            }

            var total = new object[14];
            total[0] = "RAZEM";
            for (int m = 1; m <= 12; m++) total[m] = sumy[m].ToString("N2");
            total[13] = sumy.Sum().ToString("N2");
            int i = _grid.Rows.Add(total);
            _grid.Rows[i].DefaultCellStyle.Font = new Font(_grid.Font, FontStyle.Bold);
            _grid.Rows[i].DefaultCellStyle.BackColor = Color.FromArgb(225, 235, 250);
            _grid.ClearSelection();
        }
        catch (Exception ex) { Ui.Error(this, ex); }
    }
}
