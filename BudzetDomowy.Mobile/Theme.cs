namespace BudzetDomowy.Mobile;

/// <summary>Kolory takie jak w wersji Windows.</summary>
public static class Theme
{
    public static readonly Color Primary = Color.FromArgb("#2E7D32");
    public static readonly Color Oplacone = Color.FromArgb("#DCF5DC");
    public static readonly Color PoTerminie = Color.FromArgb("#FFCDCD");
    public static readonly Color Wkrotce = Color.FromArgb("#FFEEBE");
    public static readonly Color Nieaktywne = Color.FromArgb("#EBEBEB");
    public static readonly Color Karta = Colors.White;
    public static readonly Color Tlo = Color.FromArgb("#F4F6F4");
    public static readonly Color Szary = Color.FromArgb("#666666");

    public static Label Caption(string text) => new() { Text = text, FontSize = 13, TextColor = Szary, Margin = new Thickness(0, 10, 0, 2) };

    public static Button Btn(string text, Func<Task> onClick, bool primary = true)
    {
        var b = new Button
        {
            Text = text,
            BackgroundColor = primary ? Primary : Colors.White,
            TextColor = primary ? Colors.White : Primary,
            BorderColor = Primary,
            BorderWidth = primary ? 0 : 1,
            CornerRadius = 8,
            Margin = new Thickness(0, 4)
        };
        b.Clicked += async (_, _) =>
        {
            try { await onClick(); }
            catch (Exception ex) { await Shell.Current.DisplayAlertAsync("Błąd", ex.Message, "OK"); }
        };
        return b;
    }

    /// <summary>Kwota wpisana z przecinkiem albo kropką.</summary>
    public static bool TryParseKwota(string? s, out decimal kwota) =>
        decimal.TryParse((s ?? "").Replace(" ", "").Replace('.', ','), System.Globalization.NumberStyles.Number,
            new System.Globalization.CultureInfo("pl-PL"), out kwota) && kwota >= 0;
}
