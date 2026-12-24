using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using MotionDesk.Services;

namespace MotionDesk.UI;

/// <summary>Browse and save tag collections. Choosing an item only asks the caller to show its folder.</summary>
internal sealed class ExplorerCollectionsDialog : Form
{
    private readonly ComboBox _saved = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
    private readonly CheckedListBox _tags = new() { Dock = DockStyle.Fill, CheckOnClick = true, IntegralHeight = false };
    private readonly CheckBox _all = new() { AutoSize = true };
    private readonly TextBox _contains = new() { Width = 160, MaxLength = 100 };
    private readonly TextBox _name = new() { Width = 160, MaxLength = 60 };
    private readonly ListView _results = new() { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = false };
    private readonly Label _status = new() { AutoSize = true, Dock = DockStyle.Bottom, Padding = new Padding(6) };
    private ExplorerCollections.Collection[] _collections = [];
    private bool _loading;

    /// <summary>Folder the user asked to see, or null.</summary>
    internal string? Folder { get; private set; }

    private static string Text2(string english, string greek) => MainWindow.StudioText(english, greek);

    internal ExplorerCollectionsDialog()
    {
        Text = Text2("Tag collections", "Συλλογές ετικετών");
        StartPosition = FormStartPosition.CenterParent; ClientSize = new Size(860, 520);
        MinimumSize = new Size(620, 380); MinimizeBox = false;
        BackColor = UiTheme.Surface; ForeColor = UiTheme.TextPrimary; Font = UiTheme.FontBody;

        _all.Text = Text2("Match every tag", "Όλες οι ετικέτες");
        var top = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(6) };
        Label Caption(string text) => new() { AutoSize = true, Text = text, Margin = new Padding(6, 8, 2, 0) };
        _saved.AccessibleName = Text2("Saved collection", "Αποθηκευμένη συλλογή");
        _contains.AccessibleName = Text2("Name contains", "Το όνομα περιέχει");
        _name.AccessibleName = Text2("Collection name", "Όνομα συλλογής");
        var save = new Button { AutoSize = true, Text = Text2("Save collection", "Αποθήκευση συλλογής") };
        var delete = new Button { AutoSize = true, Text = Text2("Delete collection", "Διαγραφή συλλογής") };
        top.Controls.AddRange([Caption(_saved.AccessibleName), _saved, _all, Caption(_contains.AccessibleName), _contains,
            Caption(_name.AccessibleName), _name, save, delete]);

        var side = new Panel { Dock = DockStyle.Left, Width = 190, Padding = new Padding(6, 0, 0, 0) };
        _tags.BackColor = UiTheme.Surface; _tags.ForeColor = UiTheme.TextPrimary;
        _tags.AccessibleName = Text2("Tags", "Ετικέτες");
        side.Controls.Add(_tags);
        side.Controls.Add(new Label { Dock = DockStyle.Top, Height = 22, Text = _tags.AccessibleName });

        _results.BackColor = UiTheme.Surface; _results.ForeColor = UiTheme.TextPrimary;
        _results.Columns.Add(Text2("Item", "Στοιχείο"), 420);
        _results.Columns.Add(Text2("Tags", "Ετικέτες"), 160);
        _results.Columns.Add(Text2("State", "Κατάσταση"), 100);
        _results.AccessibleName = Text2("Collection items", "Στοιχεία συλλογής");

        Controls.Add(_results); Controls.Add(side); Controls.Add(top); Controls.Add(_status);

        _tags.ItemCheck += (_, _) => { if (!_loading && IsHandleCreated) BeginInvoke(Run); };
        _all.CheckedChanged += (_, _) => { if (!_loading) Run(); };
        _contains.TextChanged += (_, _) => { if (!_loading) Run(); };
        _saved.SelectedIndexChanged += (_, _) => Choose();
        save.Click += (_, _) => Try(() =>
        {
            ExplorerCollections.Save(Current(_name.Text));
            Reload();
        });
        delete.Click += (_, _) => Try(() =>
        {
            if (_saved.SelectedItem is not string name) return;
            ExplorerCollections.Delete(name);
            Reload();
        });
        _results.DoubleClick += (_, _) => Reveal();
        _results.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Reveal(); } };
        Try(() =>
        {
            _tags.Items.AddRange(ExplorerCollections.AllTags().Cast<object>().ToArray());
            Reload();
        });
    }

    private ExplorerCollections.Collection Current(string name) =>
        new(name, _tags.CheckedItems.Cast<string>().ToArray(), _all.Checked, _contains.Text);

    private void Try(Action action)
    {
        try { action(); }
        catch (Exception ex) { _status.Text = ex.Message; }
    }

    private void Reload()
    {
        _collections = ExplorerCollections.Saved();
        _saved.Items.Clear();
        _saved.Items.AddRange(_collections.Select(c => (object)c.Name).ToArray());
        Run();
    }

    private void Choose()
    {
        if (_saved.SelectedIndex < 0) return;
        var collection = _collections[_saved.SelectedIndex];
        _loading = true;
        try
        {
            for (int i = 0; i < _tags.Items.Count; i++)
                _tags.SetItemChecked(i, collection.Tags.Contains((string)_tags.Items[i], StringComparer.CurrentCultureIgnoreCase));
            _all.Checked = collection.MatchAll; _contains.Text = collection.NameContains; _name.Text = collection.Name;
        }
        finally { _loading = false; }
        Run();
    }

    private void Run() => Try(() =>
    {
        _results.Items.Clear();
        if (_tags.CheckedItems.Count == 0 && _contains.Text.Trim().Length == 0)
        {
            _status.Text = Text2("Choose a tag or type part of a name.", "Διάλεξε ετικέτα ή γράψε μέρος ονόματος.");
            return;
        }
        var matches = ExplorerCollections.Query(Current("query"));
        _results.BeginUpdate();
        foreach (var match in matches)
            _results.Items.Add(new ListViewItem(new[] { match.Path, string.Join(", ", match.Tags),
                match.Available ? "" : Text2("Not available", "Μη διαθέσιμο") }) { Tag = match });
        _results.EndUpdate();
        _status.Text = matches.Length + Text2(" items", " στοιχεία");
    });

    private void Reveal()
    {
        if (_results.SelectedItems.Count != 1 || _results.SelectedItems[0].Tag is not ExplorerCollections.Match { Available: true } match) return;
        Folder = Directory.Exists(match.Path) ? match.Path : Path.GetDirectoryName(match.Path);
        DialogResult = DialogResult.OK;
    }
}
