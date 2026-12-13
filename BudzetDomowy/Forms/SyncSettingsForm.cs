using BudzetDomowy.Sync;

namespace BudzetDomowy.Forms;

/// <summary>Adres serwera w Cloudflare i klucz dostępu – takie same na komputerze i telefonie.</summary>
public class SyncSettingsForm : Form
{
    private readonly TextBox _txtUrl, _txtKlucz;
    private readonly Label _lblStatus;

    public SyncSettingsForm()
    {
        Text = "Synchronizacja z serwerem";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(520, 250);

        var sync = SyncService.Instance;

        var info = new Label
        {
            Text = "Dane są zapisywane na tym komputerze i wymieniane z serwerem, gdy jest internet. " +
                   "Na telefonie wpisz ten sam adres i klucz. Puste pola = synchronizacja wyłączona.",
            Location = new Point(12, 12), Size = new Size(496, 40)
        };

        var l1 = new Label { Text = "Adres serwera:", Location = new Point(12, 64), AutoSize = true };
        _txtUrl = new TextBox { Location = new Point(130, 60), Width = 378, Text = sync.Url, PlaceholderText = "https://twoj-serwer.workers.dev" };

        var l2 = new Label { Text = "Klucz dostępu:", Location = new Point(12, 98), AutoSize = true };
        _txtKlucz = new TextBox { Location = new Point(130, 94), Width = 300, Text = sync.Klucz, UseSystemPasswordChar = true };
        var show = new CheckBox { Text = "pokaż", Location = new Point(440, 96), AutoSize = true };
        show.CheckedChanged += (_, _) => _txtKlucz.UseSystemPasswordChar = !show.Checked;

        _lblStatus = new Label { Location = new Point(12, 135), Size = new Size(496, 60), Text = "Stan: " + sync.StatusText };

        var test = new Button { Text = "Zapisz i synchronizuj", Location = new Point(12, 208), Width = 170 };
        var ok = new Button { Text = "Zamknij", Location = new Point(418, 208), Width = 90, DialogResult = DialogResult.OK };

        test.Click += async (_, _) =>
        {
            test.Enabled = false;
            try
            {
                sync.Configure(_txtUrl.Text, _txtKlucz.Text);
                _txtUrl.Text = sync.Url;
                _lblStatus.Text = "Łączenie...";
                await sync.SyncNowAsync();
                _lblStatus.Text = "Stan: " + sync.StatusText;
            }
            catch (Exception ex) { Ui.Error(this, ex); }
            finally { test.Enabled = true; }
        };
        FormClosing += (_, _) =>
        {
            // zapisz także bez klikania „Zapisz i synchronizuj”
            if (_txtUrl.Text.Trim().TrimEnd('/') != sync.Url || _txtKlucz.Text.Trim() != sync.Klucz)
                sync.Configure(_txtUrl.Text, _txtKlucz.Text);
        };

        Controls.AddRange(new Control[] { info, l1, _txtUrl, l2, _txtKlucz, show, _lblStatus, test, ok });
        AcceptButton = ok;
        CancelButton = ok;
    }
}
