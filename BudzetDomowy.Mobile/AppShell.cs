using BudzetDomowy.Mobile.Pages;

namespace BudzetDomowy.Mobile;

public class AppShell : Shell
{
    public AppShell()
    {
        Shell.SetBackgroundColor(this, Theme.Primary);
        Shell.SetForegroundColor(this, Colors.White);
        Shell.SetTitleColor(this, Colors.White);
        Shell.SetTabBarBackgroundColor(this, Colors.White);
        Shell.SetTabBarForegroundColor(this, Theme.Primary);
        Shell.SetTabBarTitleColor(this, Theme.Primary);
        Shell.SetTabBarUnselectedColor(this, Colors.Gray);

        Items.Add(new TabBar
        {
            Items =
            {
                Tab("Płatności", "tab_platnosci.png", "platnosci", () => new PaymentsPage()),
                Tab("Rachunki", "tab_rachunki.png", "rachunki", () => new ObligationsPage(zajecia: false)),
                Tab("Zajęcia", "tab_zajecia.png", "zajecia", () => new ObligationsPage(zajecia: true)),
                Tab("Wydatki", "tab_wydatki.png", "wydatki", () => new ExpensesPage()),
                Tab("Więcej", "tab_wiecej.png", "wiecej", () => new MorePage()),
            }
        });
    }

    private static ShellContent Tab(string title, string icon, string route, Func<Page> page) => new()
    {
        Title = title,
        Icon = icon,
        Route = route,
        ContentTemplate = new DataTemplate(page)
    };
}
