using System.Globalization;

namespace BudzetDomowy;

public record CyklItem(int CoIle, string Nazwa)
{
    public override string ToString() => Nazwa;
}

/// <summary>Kategorie, cykle płatności i formatowanie – wspólne dla Windows i Androida.</summary>
public static class Slowniki
{
    public const string KatZajecia = "Zajęcia dzieci";

    public static readonly string[] Kategorie =
    {
        "Prąd", "Gaz", "Woda i ścieki", "Ogrzewanie", "Czynsz / administracja", "Wywóz śmieci",
        "Internet / TV / telefon", "Kredyt / pożyczka", "Ubezpieczenie", "Abonamenty",
        "Szkoła / przedszkole", "Podatki i opłaty", "Inne"
    };

    /// <summary>Kategorie wydatków z wyciągów (oprócz kategorii rachunków, które dostają operacje dopasowane do płatności).</summary>
    public const string KatPrzelewWlasny = "Przelew własny";
    public const string KatWplyw = "Wpływy";

    public static readonly string[] KategorieWydatkow =
    {
        "Spożywcze", "Jedzenie na mieście", "Zakupy internetowe", "Zakupy", "Paliwo i transport",
        "Zdrowie i drogeria", "Subskrypcje", "Dom i ogród", "Rozrywka", "Gotówka", "Przelewy", "Podatki i opłaty",
        "Inne", KatWplyw, KatPrzelewWlasny
    };

    public static readonly CyklItem[] Cykle =
    {
        new(1, "Co miesiąc"), new(2, "Co 2 miesiące"), new(3, "Kwartalnie"),
        new(6, "Co pół roku"), new(12, "Raz w roku"), new(Zobowiazanie.CyklWybraneMiesiace, "Wybrane miesiące"), new(0, "Jednorazowo")
    };

    /// <summary>Podpowiedzi lokalizacji rachunków (można wpisać własną).</summary>
    public static readonly string[] Lokalizacje = { "Radzymin Tetmajera", "Grudziądz Łąkowa", "Grudziądz Narutowicza" };

    /// <summary>Raty podatku od nieruchomości: 15 marca, maja, września i listopada.</summary>
    public const string MiesiacePodatku = "3,5,9,11";

    private static readonly CultureInfo Pl = new("pl-PL");

    public static string Cykl(int n) => Cykle.FirstOrDefault(c => c.CoIle == n)?.Nazwa ?? $"Co {n} mies.";

    public static string Money(decimal d) => d.ToString("N2", Pl) + " zł";

    public static string Date(DateTime? d) => d?.ToString("dd.MM.yyyy") ?? "";

    public static string MonthName(int rok, int miesiac)
    {
        string s = new DateTime(rok, miesiac, 1).ToString("MMMM yyyy", Pl);
        return char.ToUpper(s[0]) + s[1..];
    }
}
