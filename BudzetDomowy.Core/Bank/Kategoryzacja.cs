namespace BudzetDomowy.Bank;

/// <summary>Wstępna kategoria operacji z wyciągu na podstawie rodzaju operacji i nazwy sklepu. Użytkownik może ją potem zmienić.</summary>
public static class Kategoryzacja
{
    private static readonly (string Kategoria, string[] Slowa)[] Reguly =
    {
        ("Spożywcze", new[] { "ZABKA", "ŻABKA", "BIEDRONKA", "LIDL", "KAUFLAND", "CARREFOUR", "AUCHAN", "DINO", "NETTO", "STOKROTKA",
                              "LEWIATAN", "POLOMARKET", "INTERMARCHE", "ALDI", "FRESHMARKET", "DELIKATESY", "PIEKARNIA", "SPOLEM", "MIESNY", "MIĘSNY",
                              "BAKERY", "SUPERMARKET", "MARKET", "SPOŻYWCZ", "SPOZYWCZ", "WARZYW", "CUKIERNIA", "GROSZEK", "ABC " }),
        ("Jedzenie na mieście", new[] { "MCDONALD", "KFC", "BURGER", "PIZZA", "KEBAB", "RESTAURAC", "BISTRO", "CAFE", "KAWIARNIA",
                                        "STARBUCKS", "COSTA", "PYSZNE", "GLOVO", "WOLT", "UBER EATS", "SUSHI", "BAR " }),
        ("Paliwo i transport", new[] { "ORLEN", "BP ", "SHELL", "CIRCLE K", "MOYA", "AMIC", "LOTOS", "JAKDOJADE", "PKP", "INTERCITY",
                                       "KOLEJE", "UBER", "BOLT", "FREENOW", "MPK", "ZTM", "PARKING", "AUTOSTRADA", "E-TOLL", "MYJNIA" }),
        ("Zakupy internetowe", new[] { "ALLEGRO", "AMAZON", "TEMU", "ALIEXPRESS", "SHEIN", "ZALANDO", "EMPIK.COM", "X-KOM", "MORELE", "OLX", "VINTED" }),
        ("Zdrowie i drogeria", new[] { "APTEKA", "ROSSMANN", "HEBE", "SUPER-PHARM", "DOZ", "LEKARZ", "MEDICOVER", "LUXMED", "ENEL-MED", "DENT" }),
        ("Subskrypcje", new[] { "SPOTIFY", "NETFLIX", "YOUTUBE", "GOOGLE", "APPLE.COM", "DISNEY", "HBO", "MAX.COM", "CANAL", "PLAYER",
                                "MICROSOFT", "ANTHROPIC", "CLAUDE", "OPENAI", "CHATGPT", "STEAM", "PLAYSTATION", "XBOX", "PATREON" }),
        ("Dom i ogród", new[] { "CASTORAMA", "LEROY", "OBI", "PSB", "BRICO", "JYSK", "IKEA", "AGATA", "ACTION", "PEPCO", "REK BUD", "MROWKA", "MRÓWKA" }),
        ("Rozrywka", new[] { "KINO", "CINEMA", "MULTIKINO", "HELIOS", "TEATR", "BILET", "EVENTIM", "EBILET", "BASEN", "AQUAPARK" }),
        ("Zakupy", new[] { "MEDIA MARKT", "MEDIAEXPERT", "MEDIA EXPERT", "RTV EURO", "EMPIK", "SMYK", "DECATHLON", "H&M", "RESERVED",
                           "SINSAY", "CCC", "PEPCO", "KIK", "TEDI", "DEICHMANN", "SALON", "SKLEP" }),
    };

    public static string Kategoria(Operacja o)
    {
        string rodzaj = o.Rodzaj.ToUpperInvariant();
        string tekst = (o.Tytul + " " + o.Kontrahent).ToUpperInvariant();

        if (rodzaj.Contains("WŁASN") || rodzaj.Contains("WLASN")) return Slowniki.KatPrzelewWlasny;
        if (o.Kwota > 0) return Slowniki.KatWplyw;
        if (rodzaj.Contains("PODATK")) return "Podatki i opłaty";
        if (rodzaj.Contains("WYPŁATA") || rodzaj.Contains("WYPLATA") || rodzaj.Contains("BANKOMAT")) return "Gotówka";

        foreach (var (kat, slowa) in Reguly)
            if (slowa.Any(s => tekst.Contains(s))) return kat;

        if (rodzaj.Contains("PRZELEW") || rodzaj.Contains("P2P")) return "Przelewy";
        if (rodzaj.Contains("E-COMMERCE") || rodzaj.Contains("INTERNET")) return "Zakupy internetowe";
        if (rodzaj.Contains("KART") || rodzaj.Contains("BLIK") || rodzaj.Contains("TERMINAL")) return "Zakupy";
        return "Inne";
    }

    /// <summary>Czy to przelew na konkretny rachunek (a nie płatność kartą, gdzie numer konta to rachunek rozliczeniowy banku).</summary>
    public static bool Przelew(Operacja o)
    {
        string r = o.Rodzaj.ToUpperInvariant();
        return o.NrKonta.Length >= 20 && (r.Contains("PRZELEW") || r.Contains("ELIXIR") || r.Contains("ZLECENIE")) && !r.Contains("WŁASN") && !r.Contains("WLASN");
    }
}
