using System.Globalization;
using BudzetDomowy.Data;
using BudzetDomowy.Forms;
using BudzetDomowy.Sync;

namespace BudzetDomowy;

internal static class Program
{
    [STAThread]
    /// <param name="args">opcjonalnie: --baza &lt;ścieżka do pliku .db&gt; (np. do testów na kopii)</param>
    private static void Main(string[] args)
    {
        var culture = new CultureInfo("pl-PL");
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        Thread.CurrentThread.CurrentCulture = culture;
        Thread.CurrentThread.CurrentUICulture = culture;

        ApplicationConfiguration.Initialize();

        try
        {
            int i = Array.IndexOf(args, "--baza");
            Database.Initialize(i >= 0 && i + 1 < args.Length ? Path.GetFullPath(args[i + 1]) : null);
            Repo.EnsureGenerated(Repo.CurrentYm + 1);
        }
        catch (Exception ex)
        {
            MessageBox.Show("Nie udało się otworzyć bazy danych:\n\n" + ex.Message,
                "Budżet domowy", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        UpdateForm.SprzatnijPoAktualizacji();
        SyncService.Instance.Start();
        Application.Run(new MainForm(poAktualizacji: args.Contains(UpdateForm.ArgPoAktualizacji)));
    }
}
