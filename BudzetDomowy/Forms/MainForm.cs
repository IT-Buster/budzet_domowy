using System.Diagnostics;
using System.Text;
using BudzetDomowy.Data;
using BudzetDomowy.Sync;

namespace BudzetDomowy.Forms;

public class MainForm : Form
{
    private readonly TabControl _tabs;
    private readonly PaymentsTab _payments = new();
    private readonly ObligationsTab _obligations = new(zajecia: false);
    private readonly ObligationsTab _activities = new(zajecia: true);
    private readonly SummaryTab _summary = new();
    private readonly ExpensesTab _expenses = new();
    private readonly ToolStripStatusLabel _syncStatus = new() { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    // opis bieżącej zakładki – w prawym górnym rogu, na pasku menu
    private readonly ToolStripLabel _opisPanelu = new() { Alignment = ToolStripItemAlignment.Right, ForeColor = Color.DimGray, Font = new Font("Segoe UI", 9f, FontStyle.Italic) };

    /// <summary>Krótki opis każdej zakładki – pokazywany w prawym dolnym rogu okna.</summary>
    private static string OpisPanelu(Control? c) => c switch
    {
        PaymentsTab => "Płatności miesiąca: co trzeba zapłacić w wybranym miesiącu – zaznacz „opłacone”, kolory pokazują terminy.",
        ObligationsTab o when o.Zajecia => "Zajęcia dzieci: stałe opłaty za zajęcia – z nich powstają płatności w kolejnych miesiącach.",
        ObligationsTab => "Rachunki i zobowiązania: stałe opłaty (kwota, cykl, termin, lokalizacja) – z nich powstają płatności.",
        ExpensesTab => "Wydatki: wszystkie operacje z wyciągów bankowych – kategorie, wyszukiwanie, opłacanie rachunków.",
        SummaryTab => "Podsumowanie roczne: zaplanowane i zapłacone kwoty w miesiącach, wg kategorii albo dzieci.",
        _ => ""
    };

    private void UstawOpisPanelu() =>
        _opisPanelu.Text = OpisPanelu(_tabs.SelectedTab?.Controls.Count > 0 ? _tabs.SelectedTab.Controls[0] : null);

    public MainForm(bool poAktualizacji = false)
    {
        Text = $"Budżet domowy {UpdateForm.Obecna} – rachunki, zobowiązania i zajęcia dzieci";
        Icon = Ui.Ikona;
        Size = new Size(1280, 760);
        MinimumSize = new Size(900, 500);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9.5f);

        // --- menu
        var menu = new MenuStrip();
        var plik = new ToolStripMenuItem("&Plik");
        plik.DropDownItems.Add("Utwórz &kopię zapasową bazy...", null, (_, _) => BackupDb());
        plik.DropDownItems.Add("Otwórz &folder z bazą", null, (_, _) => OpenDbFolder());
        plik.DropDownItems.Add(new ToolStripSeparator());
        plik.DropDownItems.Add("&Zakończ", null, (_, _) => Close());
        var dane = new ToolStripMenuItem("&Dane");
        dane.DropDownItems.Add("&Dzieci...", null, (_, _) => { using var f = new ChildrenForm(); f.ShowDialog(this); RefreshCurrent(); });
        dane.DropDownItems.Add("&Przypomnienia o terminach", null, (_, _) => ShowReminder(force: true));
        dane.DropDownItems.Add("&Importuj wyciąg z banku (CSV)...", null, (_, _) =>
        {
            if (ImportForm.Uruchom(this) is not { } w) return;
            PokazZakladke(_expenses);
            RefreshCurrent();
            Ui.Info(this, $"Dodano operacji: {w.Dodane}" + (w.Oplacone > 0 ? $"\nOznaczono jako opłacone płatności: {w.Oplacone}" : ""));
        });
        dane.DropDownItems.Add("&Wykryj zapłacone z wyciągów...", null, (_, _) => { if (ImportForm.WykryjZaplacone(this)) RefreshCurrent(); });
        var widok = new ToolStripMenuItem("&Widok");
        var pokazPodsumowanie = new ToolStripMenuItem("Zakładka „Podsumowanie &roczne”") { CheckOnClick = true, Checked = PodsumowanieWidoczne };
        pokazPodsumowanie.CheckedChanged += (_, _) =>
        {
            Repo.SetSetting(KluczPodsumowanie, pokazPodsumowanie.Checked ? "1" : "0");
            UstawPodsumowanie(pokazPodsumowanie.Checked);
            if (pokazPodsumowanie.Checked) PokazZakladke(_summary);
        };
        widok.DropDownItems.Add(pokazPodsumowanie);
        var synch = new ToolStripMenuItem("&Synchronizacja");
        synch.DropDownItems.Add("Synchronizuj &teraz", null, async (_, _) =>
        {
            if (!SyncService.Instance.Skonfigurowana) { OpenSyncSettings(); return; }
            await SyncService.Instance.SyncNowAsync();
        });
        synch.DropDownItems.Add("Sprawdź &pocztę i wyciągi (Dysk) teraz", null, async (_, _) => await SprawdzPocztaIWyciagiAsync());
        synch.DropDownItems.Add(new ToolStripSeparator());
        synch.DropDownItems.Add("&Ustawienia serwera...", null, (_, _) => OpenSyncSettings());
        var pomoc = new ToolStripMenuItem("Pomo&c");
        pomoc.DropDownItems.Add("&Jak korzystać", null, (_, _) => ShowHelp());
        pomoc.DropDownItems.Add("Sprawdź &aktualizacje...", null, async (_, _) => await UpdateForm.SprawdzRecznieAsync(this));
        pomoc.DropDownItems.Add("&O programie", null, (_, _) => Ui.Info(this,
            $"Budżet domowy {UpdateForm.Obecna}\n\nhttps://budzet.bekapeka.org\nhttps://github.com/{Aktualizacje.Repozytorium}"));
        menu.Items.AddRange(new ToolStripItem[] { plik, dane, widok, synch, pomoc, _opisPanelu });
        MainMenuStrip = menu;

        // --- zakładki
        _tabs = new TabControl { Dock = DockStyle.Fill, Padding = new Point(14, 5) };
        AddTab("Płatności miesiąca", _payments);
        AddTab("Rachunki i zobowiązania", _obligations);
        AddTab("Zajęcia dzieci", _activities);
        AddTab("Wydatki (wyciągi)", _expenses);
        _stronaPodsumowania = new TabPage("Podsumowanie roczne") { Padding = new Padding(4) };
        _stronaPodsumowania.Controls.Add(_summary);
        UstawPodsumowanie(PodsumowanieWidoczne);
        _tabs.SelectedIndexChanged += (_, _) => RefreshCurrent();
        _expenses.Zaimportowano += () => _payments.RefreshData();

        // --- pasek stanu
        var status = new StatusStrip();
        status.Items.Add(_syncStatus);
        // po prawej: co pokazuje bieżąca zakładka (ścieżka bazy w dymku)

        status.ShowItemToolTips = true;
        _syncStatus.ToolTipText = "Kliknij, aby zmienić ustawienia synchronizacji.\nBaza lokalna: " + Database.DbPath;
        _tabs.SelectedIndexChanged += (_, _) => UstawOpisPanelu();
        UstawOpisPanelu();
        _syncStatus.Click += (_, _) => OpenSyncSettings();

        // zdarzenia synchronizacji przychodzą z wątku w tle
        var sync = SyncService.Instance;
        Action onStatus = () => UiThread(UpdateSyncStatus);
        Action onData = () => UiThread(RefreshCurrent);
        sync.StatusChanged += onStatus;
        sync.DataChanged += onData;
        FormClosed += (_, _) => { sync.StatusChanged -= onStatus; sync.DataChanged -= onData; };
        UpdateSyncStatus();

        Controls.Add(_tabs);
        Controls.Add(status);
        Controls.Add(menu);

        Load += (_, _) => RefreshCurrent();
        Shown += async (_, _) =>
        {
            if (poAktualizacji) Ui.Info(this, $"Program został zaktualizowany do wersji {UpdateForm.Obecna}.");
            ShowReminder(force: false);
            try { await UpdateForm.SprawdzPrzyStarcieAsync(this); }
            catch { /* sprawdzenie aktualizacji nigdy nie blokuje programu */ }
            // program bywa otwarty całymi dniami – wtedy sprawdzaj jeszcze co 6 godzin
            var co6h = new System.Windows.Forms.Timer { Interval = (int)TimeSpan.FromHours(6).TotalMilliseconds };
            co6h.Tick += async (_, _) =>
            {
                try { await UpdateForm.SprawdzPrzyStarcieAsync(this, TimeSpan.FromHours(5)); }
                catch { }
            };
            co6h.Start();
            FormClosed += (_, _) => co6h.Dispose();
        };
    }

    private void UiThread(Action a)
    {
        if (IsDisposed || !IsHandleCreated) return;
        try { BeginInvoke(a); } catch (InvalidOperationException) { }
    }

    private void UpdateSyncStatus()
    {
        var s = SyncService.Instance;
        _syncStatus.Text = s.State switch
        {
            SyncState.Wylaczona => "⚪ Synchronizacja wyłączona (kliknij, aby ustawić serwer)",
            SyncState.Trwa => "🔄 " + s.StatusText,
            SyncState.Ok => "🟢 " + s.StatusText,
            SyncState.Offline => "🟠 " + s.StatusText,
            _ => "🔴 " + s.StatusText
        };
    }

    private bool _sprawdzanie;

    /// <summary>
    /// Zleca importerowi na HP 630 sprawdzenie Gmaila i folderu „Wyciagi” na Dysku (przez serwer budżetu),
    /// czeka na wynik i pobiera nowe dane – zamiast czekać na jego cogodzinne przejście.
    /// </summary>
    private async Task SprawdzPocztaIWyciagiAsync()
    {
        if (_sprawdzanie) return;
        if (!SyncService.Instance.Skonfigurowana) { OpenSyncSettings(); return; }
        _sprawdzanie = true;
        UseWaitCursor = true;
        try
        {
            string wynik = await ImportZdalny.SprawdzTerazAsync(t => UiThread(() => _syncStatus.Text = "🔄 " + t));
            RefreshCurrent();
            Ui.Info(this, wynik);
        }
        catch (Exception ex) { Ui.Info(this, "Nie udało się sprawdzić poczty i wyciągów:\n" + ex.Message); }
        finally
        {
            _sprawdzanie = false;
            UseWaitCursor = false;
            UpdateSyncStatus();
        }
    }

    private void OpenSyncSettings()
    {
        using var f = new SyncSettingsForm();
        f.ShowDialog(this);
        UpdateSyncStatus();
        RefreshCurrent();
    }

    private void AddTab(string title, Control content)
    {
        var page = new TabPage(title) { Padding = new Padding(4) };
        page.Controls.Add(content);
        _tabs.TabPages.Add(page);
    }

    private void RefreshCurrent()
    {
        switch (_tabs.SelectedTab?.Controls.Count > 0 ? _tabs.SelectedTab.Controls[0] : null)
        {
            case PaymentsTab t: t.RefreshData(); break;
            case ObligationsTab t: t.RefreshData(); break;
            case SummaryTab t: t.RefreshData(); break;
            case ExpensesTab t: t.RefreshData(); break;
        }
    }

    // ------------------------------------------------------------ zakładka „Podsumowanie roczne” (opcjonalna)

    /// <summary>Ustawienie tylko na tym komputerze (nie synchronizuje się).</summary>
    private const string KluczPodsumowanie = "Widok.PodsumowanieRoczne";
    private TabPage? _stronaPodsumowania;
    private static bool PodsumowanieWidoczne => Repo.GetSetting(KluczPodsumowanie) == "1";

    private void UstawPodsumowanie(bool widoczne)
    {
        if (_stronaPodsumowania is null) return;
        bool jest = _tabs.TabPages.Contains(_stronaPodsumowania);
        if (widoczne && !jest) _tabs.TabPages.Add(_stronaPodsumowania);
        else if (!widoczne && jest) _tabs.TabPages.Remove(_stronaPodsumowania);
    }

    private void PokazZakladke(Control zawartosc)
    {
        foreach (TabPage p in _tabs.TabPages)
            if (p.Controls.Contains(zawartosc)) { _tabs.SelectedTab = p; break; }
        RefreshCurrent();
    }

    /// <summary>Przy starcie pokazuje płatności zaległe i te z terminem w ciągu 3 dni.</summary>
    private void ShowReminder(bool force)
    {
        try
        {
            var list = Repo.GetNieoplacone(DateTime.Today.AddDays(3));
            if (list.Count == 0)
            {
                if (force) Ui.Info(this, "Brak zaległych płatności i nic nie wymaga zapłaty w ciągu 3 dni. 👍");
                return;
            }

            var sb = new StringBuilder();
            var zalegle = list.Where(p => p.PoTerminie).ToList();
            var wkrotce = list.Where(p => !p.PoTerminie).ToList();
            if (zalegle.Count > 0)
            {
                sb.AppendLine("PO TERMINIE:");
                foreach (var p in zalegle) sb.AppendLine($"  • {p.Nazwa} – {Ui.Money(p.Kwota)} (termin {Ui.Date(p.Termin)})");
                sb.AppendLine();
            }
            if (wkrotce.Count > 0)
            {
                sb.AppendLine("DO ZAPŁATY W CIĄGU 3 DNI:");
                foreach (var p in wkrotce) sb.AppendLine($"  • {p.Nazwa} – {Ui.Money(p.Kwota)} (termin {Ui.Date(p.Termin)})");
                sb.AppendLine();
            }
            sb.Append($"Łącznie: {Ui.Money(list.Sum(p => p.Kwota))}");

            MessageBox.Show(this, sb.ToString(), "Przypomnienie o płatnościach",
                MessageBoxButtons.OK, zalegle.Count > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
        }
        catch (Exception ex) { Ui.Error(this, ex); }
    }

    private void BackupDb()
    {
        using var dlg = new SaveFileDialog
        {
            Filter = "Baza SQLite (*.db)|*.db",
            FileName = $"budzet_kopia_{DateTime.Now:yyyyMMdd_HHmm}.db"
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            if (File.Exists(dlg.FileName)) File.Delete(dlg.FileName);
            Database.Backup(dlg.FileName);
            Ui.Info(this, "Kopia zapisana:\n" + dlg.FileName);
        }
        catch (Exception ex) { Ui.Error(this, ex); }
    }

    private static void OpenDbFolder() =>
        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{Database.DbPath}\"") { UseShellExecute = true });

    private void ShowHelp() => Ui.Info(this,
        "1. W zakładce „Rachunki i zobowiązania” dodaj stałe opłaty: prąd, gaz, wodę, czynsz, internet, raty, ubezpieczenia...\n" +
        "   Ustaw kwotę, jak często się powtarza i dzień płatności.\n\n" +
        "2. W zakładce „Zajęcia dzieci” dodaj dzieci (przycisk „Dzieci...”) i ich zajęcia z opłatami.\n\n" +
        "3. Program sam tworzy listę płatności na każdy miesiąc. W zakładce „Płatności miesiąca”\n" +
        "   zaznaczasz co zostało opłacone (podwójne kliknięcie). Kwotę możesz poprawić na faktyczną z rachunku.\n\n" +
        "4. Kolory: zielony = opłacone, czerwony = po terminie, żółty = termin w ciągu 3 dni.\n" +
        "   Przy uruchomieniu program przypomina o zaległych i zbliżających się płatnościach.\n\n" +
        "5. „Podsumowanie roczne” pokazuje wydatki wg kategorii lub dziecka w każdym miesiącu.\n\n" +
        "6. „Wydatki (wyciągi)”: zaimportuj historię rachunku z banku (CSV z VeloBanku lub mBanku). Program doda wszystkie\n" +
        "   operacje z kategoriami i sam zaproponuje, które płatności z listy rachunków zostały nimi opłacone.\n\n" +
        "Baza danych: " + Database.DbPath + "\nRegularnie rób kopię zapasową (menu Plik).");
}
