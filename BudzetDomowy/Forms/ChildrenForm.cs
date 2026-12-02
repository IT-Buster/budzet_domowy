using BudzetDomowy.Data;

namespace BudzetDomowy.Forms;

/// <summary>Lista dzieci (do przypisywania zajęć i opłat).</summary>
public class ChildrenForm : Form
{
    private readonly ListBox _list;
    private readonly TextBox _txt;

    public ChildrenForm()
    {
        Text = "Dzieci";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(380, 300);

        _list = new ListBox { Location = new Point(12, 12), Size = new Size(220, 276), IntegralHeight = false };
        _list.SelectedIndexChanged += (_, _) => _txt!.Text = (_list.SelectedItem as Dziecko)?.Imie ?? "";

        _txt = new TextBox { Location = new Point(245, 12), Width = 123, PlaceholderText = "imię" };

        var add = new Button { Text = "Dodaj", Location = new Point(245, 45), Width = 123 };
        var rename = new Button { Text = "Zmień imię", Location = new Point(245, 80), Width = 123 };
        var del = new Button { Text = "Usuń", Location = new Point(245, 115), Width = 123 };
        var close = new Button { Text = "Zamknij", Location = new Point(245, 263), Width = 123, DialogResult = DialogResult.OK };

        add.Click += (_, _) => Run(() =>
        {
            if (string.IsNullOrWhiteSpace(_txt.Text)) return;
            Repo.AddDziecko(_txt.Text);
            _txt.Clear();
        });
        rename.Click += (_, _) => Run(() =>
        {
            if (_list.SelectedItem is Dziecko d && !string.IsNullOrWhiteSpace(_txt.Text)) Repo.RenameDziecko(d.Id, _txt.Text);
        });
        del.Click += (_, _) => Run(() =>
        {
            if (_list.SelectedItem is Dziecko d &&
                Ui.Confirm(this, $"Usunąć {d.Imie}? Zajęcia pozostaną, ale bez przypisanego dziecka."))
                Repo.DeleteDziecko(d.Id);
        });

        Controls.AddRange(new Control[] { _list, _txt, add, rename, del, close });
        AcceptButton = add;
        CancelButton = close;
        LoadList();
    }

    private void Run(Action a)
    {
        try { a(); }
        catch (Exception ex) { Ui.Error(this, ex); }
        LoadList();
    }

    private void LoadList()
    {
        _list.Items.Clear();
        foreach (var d in Repo.GetDzieci()) _list.Items.Add(d);
    }
}
