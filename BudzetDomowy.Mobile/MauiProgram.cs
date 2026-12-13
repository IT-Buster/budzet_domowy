using System.Globalization;
using BudzetDomowy.Data;
using BudzetDomowy.Sync;

namespace BudzetDomowy.Mobile;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var pl = new CultureInfo("pl-PL");
        CultureInfo.DefaultThreadCurrentCulture = pl;
        CultureInfo.DefaultThreadCurrentUICulture = pl;
        CultureInfo.CurrentCulture = pl;
        CultureInfo.CurrentUICulture = pl;

        // lokalna baza w prywatnym katalogu aplikacji na telefonie
        Database.Initialize(Path.Combine(FileSystem.AppDataDirectory, "budzet.db"));
        Repo.EnsureGenerated(Repo.CurrentYm + 1);
        SyncService.Instance.Start();

        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>();
        return builder.Build();
    }
}
