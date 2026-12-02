namespace BudzetDomowy.Forms;

/// <summary>Okno opłacania / edycji pojedynczej płatności.</summary>
public class PaymentForm : Form
{
    public Platnosc Result { get; }

    private readonly DateTimePicker _dtTermin, _dtZaplaty;
    private readonly NumericUpDown _numKwota;
    private readonly CheckBox _chkOplacone;
    private readonly TextBox _txtUwagi;

    public PaymentForm(Platnosc p, bool markAsPaid)
    {
        Result = p.Clone();

        Text = markAsPaid ? "Opłać: " + p.Nazwa : "Płatność: " + p.Nazwa;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;

        var t = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, Padding = new Padding(12), Dock = DockStyle.Fill };
        t.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 300));

        void Row(string label, Control c)
        {
            t.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 7, 10, 3) });
            c.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            t.Controls.Add(c);
        }

        Label Info(string text, bool bold = false) => new()
        {
            Text = text,
            AutoSize = true,
            Margin = new Padding(3, 7, 3, 3),
            Font = bold ? new Font(Control.DefaultFont, FontStyle.Bold) : Control.DefaultFont
        };

        Row("Zobowiązanie:", Info(p.Nazwa + (p.DzieckoImie != "" ? $" ({p.DzieckoImie})" : ""), bold: true));
        Row("Okres:", Info(Ui.MonthName(p.Rok, p.Miesiac)));
        if (p.Odbiorca != "") Row("Odbiorca:", Info(p.Odbiorca));
        if (p.NrKonta != "")
        {
            var konto = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
            konto.Controls.Add(Info(p.NrKonta));
            konto.Controls.Add(Ui.Btn("Kopiuj", (_, _) => Clipboard.SetText(p.NrKonta)));
            Row("Nr konta:", konto);
        }

        _dtTermin = new DateTimePicker { Format = DateTimePickerFormat.Short, Value = p.Termin };
        Row("Termin płatności:", _dtTermin);

        _numKwota = new NumericUpDown { DecimalPlaces = 2, Maximum = 10_000_000, Increment = 10, ThousandsSeparator = true, Value = p.Kwota };
        Row("Kwota [zł]:", _numKwota);

        _chkOplacone = new CheckBox { Text = "Opłacone", AutoSize = true, Checked = p.Oplacone || markAsPaid };
        Row("", _chkOplacone);

        _dtZaplaty = new DateTimePicker { Format = DateTimePickerFormat.Short, Value = p.DataZaplaty ?? DateTime.Today };
        Row("Data zapłaty:", _dtZaplaty);
        _chkOplacone.CheckedChanged += (_, _) => _dtZaplaty.Enabled = _chkOplacone.Checked;
        _dtZaplaty.Enabled = _chkOplacone.Checked;

        _txtUwagi = new TextBox { Text = p.Uwagi, Multiline = true, Height = 50 };
        Row("Uwagi:", _txtUwagi);

        var buttons = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 10, 0, 0) };
        var ok = new Button { Text = "Zapisz", DialogResult = DialogResult.OK, AutoSize = true };
        var cancel = new Button { Text = "Anuluj", DialogResult = DialogResult.Cancel, AutoSize = true };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(ok);
        t.Controls.Add(buttons);
        t.SetColumnSpan(buttons, 2);

        AcceptButton = ok;
        CancelButton = cancel;
        Controls.Add(t);

        ok.Click += (_, _) =>
        {
            Result.Termin = _dtTermin.Value.Date;
            Result.Kwota = _numKwota.Value;
            Result.Oplacone = _chkOplacone.Checked;
            Result.DataZaplaty = _chkOplacone.Checked ? _dtZaplaty.Value.Date : null;
            Result.Uwagi = _txtUwagi.Text;
        };

        Shown += (_, _) => { _numKwota.Focus(); _numKwota.Select(0, _numKwota.Text.Length); };
    }
}
