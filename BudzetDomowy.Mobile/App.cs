using BudzetDomowy.Sync;

namespace BudzetDomowy.Mobile;

public class App : Application
{
    public App()
    {
        // czarny tekst zamiast domyślnego szarego
        var text = Color.FromArgb("#1B1B1B");
        Resources.Add(new Style(typeof(Label)) { Setters = { new Setter { Property = Label.TextColorProperty, Value = text } } });
        Resources.Add(new Style(typeof(Entry)) { Setters = { new Setter { Property = Entry.TextColorProperty, Value = text } } });
        Resources.Add(new Style(typeof(Picker)) { Setters = { new Setter { Property = Picker.TextColorProperty, Value = text } } });
        Resources.Add(new Style(typeof(DatePicker)) { Setters = { new Setter { Property = DatePicker.TextColorProperty, Value = text } } });
        UserAppTheme = AppTheme.Light;
    }

    protected override Window CreateWindow(Microsoft.Maui.IActivationState? activationState)
    {
        var window = new Window(new AppShell()) { Title = "Budżet domowy" };
        // po powrocie do aplikacji od razu pobierz zmiany z komputera, a nowej wersji szukaj najwyżej co godzinę
        // (Android często tylko wznawia aplikację zamiast uruchamiać ją od nowa)
        window.Resumed += (_, _) =>
        {
            _ = SyncService.Instance.SyncNowAsync();
            _ = Aktualizator.SprawdzPrzyStarcieAsync(TimeSpan.FromHours(1));
        };
        // nowa wersja na GitHubie – przy każdym uruchomieniu, kilka sekund po starcie
        window.Created += (_, _) => _ = Task.Delay(TimeSpan.FromSeconds(4)).ContinueWith(_ => Aktualizator.SprawdzPrzyStarcieAsync()).Unwrap();
        return window;
    }
}
