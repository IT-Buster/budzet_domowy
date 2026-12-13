using BudzetDomowy.Sync;

namespace BudzetDomowy.Mobile.Pages;

/// <summary>Pasek u góry ekranu: stan synchronizacji. Dotknięcie = synchronizuj teraz.</summary>
public class SyncBar : Border
{
    private readonly Label _lbl = new() { FontSize = 12, TextColor = Colors.Black, LineBreakMode = LineBreakMode.TailTruncation };

    public SyncBar()
    {
        Padding = new Thickness(12, 6);
        StrokeThickness = 0;
        Content = _lbl;
        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) =>
        {
            if (!SyncService.Instance.Skonfigurowana) await Shell.Current.GoToAsync("//wiecej");
            else await SyncService.Instance.SyncNowAsync();
        };
        GestureRecognizers.Add(tap);
        Loaded += (_, _) => { SyncService.Instance.StatusChanged += OnStatus; Update(); };
        Unloaded += (_, _) => SyncService.Instance.StatusChanged -= OnStatus;
    }

    private void OnStatus() => MainThread.BeginInvokeOnMainThread(Update);

    private void Update()
    {
        var s = SyncService.Instance;
        (BackgroundColor, _lbl.Text) = s.State switch
        {
            SyncState.Wylaczona => (Theme.Nieaktywne, "⚪ Synchronizacja wyłączona – dotknij, aby ustawić serwer"),
            SyncState.Trwa => (Theme.Nieaktywne, "🔄 " + s.StatusText),
            SyncState.Ok => (Theme.Oplacone, "🟢 " + s.StatusText),
            SyncState.Offline => (Theme.Wkrotce, "🟠 " + s.StatusText),
            _ => (Theme.PoTerminie, "🔴 " + s.StatusText)
        };
    }
}
