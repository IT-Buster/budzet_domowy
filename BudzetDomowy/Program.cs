using System.Globalization;
using BudzetDomowy.Data;
using BudzetDomowy.Forms;

namespace BudzetDomowy;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        var culture = new CultureInfo("pl-PL");
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        Thread.CurrentThread.CurrentCulture = culture;
        Thread.CurrentThread.CurrentUICulture = culture;

        ApplicationConfiguration.Initialize();

        try
        {
            Database.Initialize();
            Repo.EnsureGenerated(Repo.CurrentYm + 1);
        }
        catch (Exception ex)
        {
            MessageBox.Show("Nie udało się otworzyć bazy danych:\n\n" + ex.Message,
                "Budżet domowy", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        Application.Run(new MainForm());
    }
}
