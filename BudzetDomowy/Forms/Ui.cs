using System.Globalization;

namespace BudzetDomowy.Forms;

/// <summary>Wspólne elementy interfejsu.</summary>
internal static class Ui
{
    public const string KatZajecia = Slowniki.KatZajecia;
    public static string[] Kategorie => Slowniki.Kategorie;
    public static CyklItem[] Cykle => Slowniki.Cykle;

    public static readonly Color KolorOplacone = Color.FromArgb(220, 245, 220);
    public static readonly Color KolorPoTerminie = Color.FromArgb(255, 205, 205);
    public static readonly Color KolorWkrotce = Color.FromArgb(255, 238, 190);
    public static readonly Color KolorNieaktywne = Color.FromArgb(235, 235, 235);

    public static string Cykl(int n) => Slowniki.Cykl(n);
    public static string Money(decimal d) => Slowniki.Money(d);
    public static string Date(DateTime? d) => Slowniki.Date(d);
    public static string MonthName(int rok, int miesiac) => Slowniki.MonthName(rok, miesiac);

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
