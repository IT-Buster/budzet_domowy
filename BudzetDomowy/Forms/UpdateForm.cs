using System.Diagnostics;
using System.Reflection;

namespace BudzetDomowy.Forms;

/// <summary>
/// Samoaktualizacja wersji Windows. Pobiera nowy plik .exe z wydania na GitHubie (z kontrolą SHA-256),
/// zmienia nazwę działającego pliku na „.stara” (Windows na to pozwala), wstawia nowy na jego miejsce
/// i uruchamia program od nowa. Stary plik usuwa <see cref="SprzatnijPoAktualizacji"/> przy następnym starcie.
/// </summary>
public class UpdateForm : Form
{
    public const string ArgPoAktualizacji = "--po-aktualizacji";

    public static Version Obecna => Aktualizacje.Normalizuj(Assembly.GetEntryAssembly()?.GetName().Version ?? new Version(0, 0, 0));

    private static string? Exe => Environment.ProcessPath;

    /// <summary>Podmiana pliku działa tylko dla wersji „jeden plik .exe” (z wydania), nie przy uruchomieniu z kodu źródłowego.</summary>
    private static bool MoznaPodmienic =>
        string.IsNullOrEmpty(typeof(UpdateForm).Assembly.Location) && Exe is not null &&
        !Path.GetFileName(Exe).Equals("dotnet.exe", StringComparison.OrdinalIgnoreCase);

    private readonly Wydanie _w;
    private bool _tylkoStrona;
    private readonly ProgressBar _bar = new() { Width = 460, Height = 18, Visible = false };
    private readonly Label _status;
    private readonly Button _btnTeraz, _btnPozniej, _btnPomin;

    /// <summary>Usuwa plik poprzedniej wersji po aktualizacji (stary proces może jeszcze chwilę się zamykać).</summary>
    public static void SprzatnijPoAktualizacji()
    {
        if (Exe is null) return;
        string stara = Exe + ".stara";
        if (!File.Exists(stara)) return;
        _ = Task.Run(async () =>
        {
            for (int i = 0; i < 20; i++)
            {
                try { File.Delete(stara); return; }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { await Task.Delay(500); }
            }
        });
    }

    private static bool _oknoOtwarte;

    /// <summary>
    /// Sprawdzenie przy każdym uruchomieniu (i co kilka godzin, gdy program jest otwarty długo – <paramref name="minOdstep"/>):
    /// okno tylko wtedy, gdy jest nowsza wersja.
    /// </summary>
    public static async Task SprawdzPrzyStarcieAsync(Form owner, TimeSpan? minOdstep = null)
    {
        if (_oknoOtwarte) return;
        var w = await Aktualizacje.SprawdzAutomatycznieAsync(Obecna, minOdstep);
        if (w is null || owner.IsDisposed || _oknoOtwarte) return;
        _oknoOtwarte = true;
        try
        {
            using var f = new UpdateForm(w);
            f.ShowDialog(owner);
        }
        finally { _oknoOtwarte = false; }
    }

    /// <summary>Menu „Pomoc → Sprawdź aktualizacje”.</summary>
    public static async Task SprawdzRecznieAsync(Form owner)
    {
        owner.UseWaitCursor = true;
        Wydanie? w;
        try { w = await Aktualizacje.NajnowszeAsync(); }
        finally { owner.UseWaitCursor = false; }

        if (w is null)
            Ui.Info(owner, "Nie udało się sprawdzić aktualizacji (brak internetu albo brak wydań na GitHubie).");
        else if (w.Wersja <= Obecna)
            Ui.Info(owner, $"Masz najnowszą wersję ({Obecna}).");
        else
        {
            using var f = new UpdateForm(w);
            f.ShowDialog(owner);
        }
    }

    private UpdateForm(Wydanie w)
    {
        _w = w;
        Text = "Aktualizacja programu";
        Icon = Ui.Ikona;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Font = new Font("Segoe UI", 9.5f);

        var p = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, Padding = new Padding(14), Dock = DockStyle.Fill };
        p.Controls.Add(Ui.Lbl($"Dostępna jest nowa wersja {w.Wersja} (masz {Obecna}).", bold: true));
        if (w.Opis.Length > 0)
            p.Controls.Add(new TextBox
            {
                Text = w.Opis.Replace("\r\n", "\n").Replace("\n", Environment.NewLine), Multiline = true, ReadOnly = true,
                ScrollBars = ScrollBars.Vertical, Width = 460, Height = 160, BackColor = SystemColors.Window
            });
        _status = Ui.Lbl(MoznaPodmienic && w.Windows is not null
            ? $"Program pobierze nowy plik ({w.Windows.Rozmiar / 1048576.0:N0} MB), sprawdzi jego sumę kontrolną i uruchomi się ponownie. Dane zostają bez zmian."
            : "Ta kopia programu nie może zaktualizować się sama – otworzę stronę wydania, skąd pobierzesz nowy plik.");
        _status.MaximumSize = new Size(460, 0);
        p.Controls.Add(_status);
        p.Controls.Add(_bar);

        var buttons = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0, 10, 0, 0) };
        _btnTeraz = Ui.Btn("Zaktualizuj teraz", async (_, _) => await AktualizujAsync());
        _btnPozniej = Ui.Btn("Później", (_, _) => Close());
        _btnPomin = Ui.Btn("Pomiń tę wersję", (_, _) => { Aktualizacje.Pomin(_w); Close(); });
        buttons.Controls.AddRange(new Control[] { _btnTeraz, _btnPozniej, _btnPomin });
        p.Controls.Add(buttons);
        Controls.Add(p);
        AcceptButton = _btnTeraz;
    }

    private async Task AktualizujAsync()
    {
        if (_tylkoStrona || !MoznaPodmienic || _w.Windows is null)
        {
            Process.Start(new ProcessStartInfo(_w.StronaUrl) { UseShellExecute = true });
            Close();
            return;
        }

        string exe = Exe!;
        string nowa = exe + ".nowa", stara = exe + ".stara";
        _btnTeraz.Enabled = _btnPozniej.Enabled = _btnPomin.Enabled = false;
        _bar.Visible = true;
        _status.Text = "Pobieranie…";
        try
        {
            await Aktualizacje.PobierzAsync(_w.Windows, nowa, new Progress<double>(v => _bar.Value = (int)(v * 100)));
            _status.Text = "Instalowanie…";

            File.Move(exe, stara, overwrite: true);
            try { File.Move(nowa, exe); }
            catch { File.Move(stara, exe); throw; }   // przywróć działającą wersję

            // te same opcje co teraz (np. --baza), plus informacja dla nowej wersji, że to restart po aktualizacji
            var psi = new ProcessStartInfo(exe) { UseShellExecute = false };
            foreach (var a in Environment.GetCommandLineArgs().Skip(1).Where(a => a != ArgPoAktualizacji)) psi.ArgumentList.Add(a);
            psi.ArgumentList.Add(ArgPoAktualizacji);
            Process.Start(psi);
            Application.Exit();
        }
        catch (Exception ex)
        {
            if (File.Exists(nowa)) try { File.Delete(nowa); } catch { /* najwyżej zostanie */ }
            _bar.Visible = false;
            _status.Text = "Nie udało się zaktualizować: " + ex.Message +
                           (ex is UnauthorizedAccessException ? " (brak uprawnień do folderu programu – pobierz nową wersję ze strony wydania)." : "");
            _btnTeraz.Text = "Otwórz stronę wydania";
            _btnTeraz.Enabled = _btnPozniej.Enabled = true;
            _tylkoStrona = true;
        }
    }
}
