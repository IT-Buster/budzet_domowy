using BudzetDomowy.Data;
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

    /// <summary>Ikona programu (z pliku .exe – ApplicationIcon w csproj) do okien.</summary>
    public static Icon? Ikona { get; } = Environment.ProcessPath is string p ? Icon.ExtractAssociatedIcon(p) : null;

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

    public static Button Btn(string text, EventHandler onClick, string? podpowiedz = null)
    {
        var b = new Button { Text = text, AutoSize = true, Padding = new Padding(6, 3, 6, 3), Margin = new Padding(3) };
        b.Click += onClick;
        Podpowiedz(b, podpowiedz ?? (Podpowiedzi.TryGetValue(text, out var t) ? t : null));
        return b;
    }

    /// <summary>
    /// Uzupełnia listę filtra lokalizacji (zachowuje wybór) i zwraca wybraną pozycję.
    /// Pierwsze dwie pozycje to „wszystkie” i „bez lokalizacji”.
    /// </summary>
    public static string WypelnijLokalizacje(ComboBox? cmb, string wszystkie, string bez)
    {
        if (cmb is null) return wszystkie;
        string wybrana = cmb.SelectedItem as string ?? wszystkie;
        var nowe = new[] { wszystkie }.Concat(Repo.GetLokalizacje()).Append(bez).ToArray();
        if (!cmb.Items.Cast<string>().SequenceEqual(nowe))
        {
            cmb.BeginUpdate();
            cmb.Items.Clear();
            cmb.Items.AddRange(nowe);
            cmb.EndUpdate();
        }
        int i = Array.IndexOf(nowe, wybrana);
        if (cmb.SelectedIndex != Math.Max(0, i)) cmb.SelectedIndex = Math.Max(0, i);   // wywoła RefreshData tylko przy zmianie
        return nowe[Math.Max(0, i)];
    }

    // ------------------------------------------------------------ podpowiedzi po najechaniu myszą

    private static readonly ToolTip Dymek = new() { AutoPopDelay = 15000, InitialDelay = 400, ReshowDelay = 200, ShowAlways = true };

    /// <summary>Dymek z objaśnieniem po najechaniu myszą na kontrolkę.</summary>
    public static T Podpowiedz<T>(T c, string? tekst) where T : Control
    {
        if (!string.IsNullOrEmpty(tekst)) Dymek.SetToolTip(c, tekst);
        return c;
    }

    /// <summary>Objaśnienia przycisków (po tekście przycisku), żeby każdy przycisk w programie miał podpowiedź.</summary>
    private static readonly Dictionary<string, string> Podpowiedzi = new()
    {
        ["◀ Poprzedni"] = "Pokaż poprzedni miesiąc.",
        ["Następny ▶"] = "Pokaż następny miesiąc.",
        ["Bieżący miesiąc"] = "Wróć do bieżącego miesiąca.",
        ["✔ Opłać..."] = "Oznacz zaznaczoną płatność jako opłaconą – możesz poprawić kwotę i datę zapłaty.\nTo samo: podwójne kliknięcie albo spacja.",
        ["↺ Cofnij opłacenie"] = "Przywróć zaznaczoną płatność do nieopłaconych (np. gdy oznaczona przez pomyłkę).",
        ["✎ Edytuj pozycję..."] = "Zmień termin, kwotę albo uwagi tylko tej jednej płatności (rachunek się nie zmienia).",
        ["Kopiuj nr konta"] = "Skopiuj numer konta odbiorcy do schowka – wklej go w banku przy przelewie.",
        ["Usuń pozycję z miesiąca"] = "Usuń tę płatność tylko z tego miesiąca (np. gdy w tym miesiącu nic nie trzeba płacić).",
        ["🔎 Wykryj zapłacone z wyciągów..."] = "Przeszukaj wczytane wyciągi bankowe (zakładka Wydatki) i zaproponuj oznaczenie\nnieopłaconych płatności jako opłacone, jeśli znajdzie pasujący przelew.",
        ["+ Dodaj zobowiązanie..."] = "Dodaj nowy stały rachunek: prąd, czynsz, podatek, abonament, rata…",
        ["+ Dodaj zajęcia..."] = "Dodaj nowe zajęcia dziecka z opłatą (np. basen, judo, angielski).",
        ["✎ Edytuj..."] = "Zmień zaznaczony rachunek – nowe ustawienia obejmą nieopłacone płatności od bieżącego miesiąca.",
        ["✖ Usuń"] = "Usuń zaznaczoną pozycję. Jeśli ma opłaconą historię, możesz ją tylko wyłączyć (historia zostanie).",
        ["Dzieci..."] = "Dodaj, zmień albo usuń dzieci, do których przypisujesz zajęcia i opłaty.",
        ["📥 Importuj wyciąg z banku..."] = "Wczytaj historię rachunku w CSV z VeloBanku albo mBanku.\nOperacje trafią do zakładki Wydatki, przelewy za rachunki oznaczą płatności jako opłacone.",
        ["Wyczyść filtry"] = "Usuń wyszukiwanie, kwotę od–do i wybór kategorii – pokaż wszystkie operacje miesiąca.",
        ["Zmień kategorię..."] = "Zmień kategorię zaznaczonej operacji (możesz wpisać własną).",
        ["➕ Jako rachunek..."] = "Utwórz stały rachunek z zaznaczonej operacji (formularz wypełni się sam);\nta operacja od razu opłaci płatność ze swojego miesiąca.",
        ["➕ Jako zajęcia..."] = "Utwórz zajęcia dziecka z zaznaczonej operacji; operacja opłaci płatność ze swojego miesiąca.",
        ["🔗 Przypisz do płatności..."] = "Wskaż, którą nieopłaconą płatność opłaca zaznaczona operacja.",
        ["Zaznacz wszystkie"] = "Zaznacz wszystkie propozycje na liście.",
        ["Odznacz wszystkie"] = "Odznacz wszystkie propozycje na liście.",
        ["Zaktualizuj teraz"] = "Pobierz nową wersję z GitHuba (sprawdzana suma SHA-256) i uruchom ją ponownie.",
        ["Później"] = "Zamknij okno – program przypomni o aktualizacji przy następnym sprawdzeniu.",
        ["Pomiń tę wersję"] = "Nie przypominaj o tej wersji (o kolejnej przypomni).",
        ["Kopiuj"] = "Skopiuj do schowka.",
    };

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
