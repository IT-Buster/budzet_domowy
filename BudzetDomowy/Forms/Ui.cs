using System.Globalization;

namespace BudzetDomowy.Forms;

public record CyklItem(int CoIle, string Nazwa)
{
    public override string ToString() => Nazwa;
}

/// <summary>Wspólne elementy interfejsu.</summary>
internal static class Ui
{
    public const string KatZajecia = "Zajęcia dzieci";

    public static readonly string[] Kategorie =
    {
        "Prąd", "Gaz", "Woda i ścieki", "Ogrzewanie", "Czynsz / administracja", "Wywóz śmieci",
        "Internet / TV / telefon", "Kredyt / pożyczka", "Ubezpieczenie", "Abonamenty",
        "Szkoła / przedszkole", "Podatki i opłaty", "Inne"
    };

    public static readonly CyklItem[] Cykle =
    {
        new(1, "Co miesiąc"), new(2, "Co 2 miesiące"), new(3, "Kwartalnie"),
        new(6, "Co pół roku"), new(12, "Raz w roku"), new(0, "Jednorazowo")
    };

    public static readonly Color KolorOplacone = Color.FromArgb(220, 245, 220);
    public static readonly Color KolorPoTerminie = Color.FromArgb(255, 205, 205);
    public static readonly Color KolorWkrotce = Color.FromArgb(255, 238, 190);
    public static readonly Color KolorNieaktywne = Color.FromArgb(235, 235, 235);

    public static string Cykl(int n) => Cykle.FirstOrDefault(c => c.CoIle == n)?.Nazwa ?? $"Co {n} mies.";

    public static string Money(decimal d) => d.ToString("N2", CultureInfo.CurrentCulture) + " zł";

    public static string Date(DateTime? d) => d?.ToString("dd.MM.yyyy") ?? "";

    public static string MonthName(int rok, int miesiac)
    {
        string s = new DateTime(rok, miesiac, 1).ToString("MMMM yyyy", CultureInfo.CurrentCulture);
        return char.ToUpper(s[0]) + s[1..];
    }

    public static DataGridView Grid()
    {
        var g = new DataGridView
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = false,
            RowHeadersVisible = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
            BackgroundColor = SystemColors.Window,
            BorderStyle = BorderStyle.None,
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize,
        };
        g.RowTemplate.Height = 26;
        g.DefaultCellStyle.SelectionBackColor = Color.FromArgb(0, 102, 204);
        g.DefaultCellStyle.SelectionForeColor = Color.White;
        g.ColumnHeadersDefaultCellStyle.Font = new Font(g.Font, FontStyle.Bold);
        return g;
    }

    public static DataGridViewColumn Col(DataGridView g, string header, float weight = 100, bool right = false)
    {
        var c = new DataGridViewTextBoxColumn
        {
            HeaderText = header,
            FillWeight = weight,
            SortMode = DataGridViewColumnSortMode.NotSortable
        };
        if (right) c.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        g.Columns.Add(c);
        return c;
    }

    public static Button Btn(string text, EventHandler onClick)
    {
        var b = new Button { Text = text, AutoSize = true, Padding = new Padding(6, 3, 6, 3), Margin = new Padding(3) };
        b.Click += onClick;
        return b;
    }

    public static FlowLayoutPanel Bar(DockStyle dock) => new()
    {
        Dock = dock,
        AutoSize = true,
        AutoSizeMode = AutoSizeMode.GrowAndShrink,
        Padding = new Padding(4),
        WrapContents = true
    };

    public static Label Lbl(string text, bool bold = false) => new()
    {
        Text = text,
        AutoSize = true,
        Margin = new Padding(6, 9, 6, 3),
        Font = bold ? new Font(Control.DefaultFont, FontStyle.Bold) : Control.DefaultFont
    };

    public static void Info(IWin32Window owner, string msg) =>
        MessageBox.Show(owner, msg, "Budżet domowy", MessageBoxButtons.OK, MessageBoxIcon.Information);

    public static void Error(IWin32Window owner, Exception ex) =>
        MessageBox.Show(owner, ex.Message, "Błąd", MessageBoxButtons.OK, MessageBoxIcon.Error);

    public static bool Confirm(IWin32Window owner, string msg) =>
        MessageBox.Show(owner, msg, "Potwierdź", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
}
