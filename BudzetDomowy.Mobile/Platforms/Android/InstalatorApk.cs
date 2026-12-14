using Android.Content;
using Android.Provider;

namespace BudzetDomowy.Mobile.Platforms.Android;

/// <summary>Zgoda Androida na instalowanie aplikacji z tej aplikacji (potrzebna do samoaktualizacji, od Androida 8).</summary>
public static class InstalatorApk
{
    public static bool MoznaInstalowac() =>
        !OperatingSystem.IsAndroidVersionAtLeast(26) || global::Android.App.Application.Context.PackageManager!.CanRequestPackageInstalls();

    public static void OtworzUstawienia()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(26)) return;   // Android 7: zgoda „nieznane źródła” w ustawieniach systemu
        var ctx = global::Android.App.Application.Context;
        var intent = new Intent(Settings.ActionManageUnknownAppSources, global::Android.Net.Uri.Parse("package:" + ctx.PackageName));
        intent.AddFlags(ActivityFlags.NewTask);
        ctx.StartActivity(intent);
    }
}
