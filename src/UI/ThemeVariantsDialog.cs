using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using MotionDesk.Services;

namespace MotionDesk.UI;

/// <summary>Side-by-side theme comparison and non-destructive component reuse. Saves a new variant only.</summary>
internal sealed class ThemeVariantsDialog : Form
{
    private readonly ComboBox _left = Picker(), _right = Picker();
    private readonly ListView _differences = new() { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true };
    private readonly CheckedListBox _take = new() { Dock = DockStyle.Fill, CheckOnClick = true, IntegralHeight = false };
    private readonly TextBox _name = new() { Width = 220, MaxLength = 50 };
    private readonly Button _save = new() { AutoSize = true };
    private readonly Label _status = new() { AutoSize = true };
    private readonly Dictionary<string, ThemeRecipeVariants.Recipe> _files = new(StringComparer.Ordinal);
    private readonly ThemeRecipeVariants.Component[] _components = Enum.GetValues<ThemeRecipeVariants.Component>();
    private static string Current => MainWindow.StudioText("Current settings", "Τρέχουσες ρυθμίσεις");

    internal ThemeVariantsDialog()
    {
        Text = MainWindow.StudioText("Compare theme variants", "Σύγκριση παραλλαγών θέματος");
        StartPosition = FormStartPosition.CenterParent; ClientSize = new Size(900, 560);
        MinimumSize = new Size(640, 420); MinimizeBox = false;
        BackColor = UiTheme.Surface; ForeColor = UiTheme.TextPrimary; Font = UiTheme.FontBody;

        var top = Row(DockStyle.Top);
        var open = new Button { AutoSize = true, Text = MainWindow.StudioText("Open theme file…", "Άνοιγμα αρχείου θέματος…") };
        open.Click += (_, _) => OpenFile();
        top.Controls.Add(Caption(MainWindow.StudioText("Base (A)", "Βάση (Α)"))); top.Controls.Add(_left);
        top.Controls.Add(Caption(MainWindow.StudioText("Compare with (B)", "Σύγκριση με (Β)"))); top.Controls.Add(_right);
        top.Controls.Add(open);

        _differences.BackColor = UiTheme.Surface; _differences.ForeColor = UiTheme.TextPrimary;
        _differences.Columns.Add(MainWindow.StudioText("Component", "Ενότητα"), 120);
        _differences.Columns.Add(MainWindow.StudioText("Setting", "Ρύθμιση"), 200);
        _differences.Columns.Add("A", 190); _differences.Columns.Add("B", 190);
        _differences.AccessibleName = MainWindow.StudioText("Differences", "Διαφορές");

        var side = new Panel { Dock = DockStyle.Right, Width = 200, Padding = new Padding(6, 0, 0, 0) };
        _take.BackColor = UiTheme.Surface; _take.ForeColor = UiTheme.TextPrimary;
        _take.AccessibleName = MainWindow.StudioText("Take from B", "Πάρε από τη Β");
        foreach (var component in _components) _take.Items.Add(Name(component));
        side.Controls.Add(_take);
        side.Controls.Add(new Label { Dock = DockStyle.Top, Height = 24, Text = _take.AccessibleName });

        var bottom = Row(DockStyle.Bottom);
        _save.Text = MainWindow.StudioText("Save as new variant", "Αποθήκευση ως νέα παραλλαγή");
        _save.Click += (_, _) => SaveVariant();
        _name.AccessibleName = MainWindow.StudioText("Variant name", "Όνομα παραλλαγής");
        bottom.Controls.Add(Caption(_name.AccessibleName)); bottom.Controls.Add(_name);
        bottom.Controls.Add(_save); bottom.Controls.Add(_status);

        Controls.Add(_differences); Controls.Add(side); Controls.Add(top); Controls.Add(bottom);
        Fill();
        _left.SelectedIndexChanged += (_, _) => Refresh(null);
        _right.SelectedIndexChanged += (_, _) => Refresh(null);
        _left.SelectedIndex = 0; _right.SelectedIndex = _right.Items.Count > 1 ? 1 : 0;
    }

    private static ComboBox Picker() => new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
    private static Label Caption(string text) => new() { AutoSize = true, Text = text, Margin = new Padding(6, 8, 2, 0) };
    private static FlowLayoutPanel Row(DockStyle dock) =>
        new() { Dock = dock, AutoSize = true, WrapContents = true, Padding = new Padding(6) };

    private static string Name(ThemeRecipeVariants.Component component) => component switch
    {
        ThemeRecipeVariants.Component.Explorer => MainWindow.StudioText("Explorer", "Εξερεύνηση"),
        ThemeRecipeVariants.Component.Taskbar => MainWindow.StudioText("Taskbar", "Γραμμή εργασιών"),
        ThemeRecipeVariants.Component.StartButton => MainWindow.StudioText("Start button", "Κουμπί Έναρξης"),
        ThemeRecipeVariants.Component.HotCorners => MainWindow.StudioText("Hot corners", "Ενεργές γωνίες"),
        ThemeRecipeVariants.Component.Materials => MainWindow.StudioText("Materials", "Υλικά"),
        _ => MainWindow.StudioText("Weather scene", "Σκηνή καιρού")
    };

    private void Fill()
    {
        var names = new[] { Current }.Concat(ThemeRecipeVariants.LocalNames()).Concat(_files.Keys).ToArray();
        foreach (var picker in new[] { _left, _right })
        {
            var selected = picker.SelectedItem as string;
            picker.Items.Clear(); picker.Items.AddRange(names.Cast<object>().ToArray());
            if (selected != null) picker.SelectedItem = selected;
        }
    }

    private ThemeRecipeVariants.Recipe Load(ComboBox picker)
    {
        var name = picker.SelectedItem as string ?? Current;
        if (name == Current) return ThemeRecipeVariants.Current("Current");
        return _files.TryGetValue(name, out var recipe) ? recipe : ThemeRecipeVariants.Local(name);
    }

    private void Refresh(string? message)
    {
        if (_left.SelectedIndex < 0 || _right.SelectedIndex < 0) return;
        try
        {
            var rows = ThemeRecipeVariants.Compare(Load(_left), Load(_right));
            _differences.BeginUpdate();
            _differences.Items.Clear();
            foreach (var row in rows)
                _differences.Items.Add(new ListViewItem(new[] { Name(row.Component), row.Setting, row.Left, row.Right }));
            _differences.EndUpdate();
            _save.Enabled = true;
            _status.Text = message ?? (rows.Count == 0
                ? MainWindow.StudioText("No differences.", "Καμία διαφορά.")
                : rows.Count + MainWindow.StudioText(" differences", " διαφορές"));
        }
        catch (Exception ex) { _differences.Items.Clear(); _save.Enabled = false; _status.Text = ex.Message; }
    }

    private void OpenFile()
    {
        using var picker = new OpenFileDialog { Filter = "Opsis Theme (*.opsis-theme)|*.opsis-theme", CheckFileExists = true };
        if (picker.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            var recipe = ThemeRecipeVariants.FromBundle(picker.FileName);
            var key = System.IO.Path.GetFileName(picker.FileName);
            _files[key] = recipe; Fill(); _right.SelectedItem = key; Refresh(null);
        }
        catch (Exception ex) { _status.Text = ex.Message; }
    }

    private void SaveVariant()
    {
        try
        {
            var take = _take.CheckedIndices.Cast<int>().Select(i => _components[i]).ToArray();
            var recipe = ThemeRecipeVariants.Compose(Load(_left), Load(_right), take, _name.Text);
            ThemeRecipeVariants.Save(recipe);
            Fill();
            Refresh(MainWindow.StudioText("Saved. Nothing was applied: ", "Αποθηκεύτηκε. Δεν εφαρμόστηκε τίποτα: ") + recipe.Scene.Name);
        }
        catch (Exception ex) { _status.Text = ex.Message; }
    }
}
