using System.Text.Json;
using MotionDesk.Services;
using MotionDesk.Widgets;

namespace MotionDesk.UI;

public sealed partial class MainWindow
{
    private void BuildWidgetCatalog(Control panel)
    {
        var catalog = AddCardSection(panel, StudioText("Widget add-on catalog", "Κατάλογος πρόσθετων widgets"));
        var list = new ListBox { Name = "widget-catalog-list", Width = 680, Height = 176, IntegralHeight = false, BackColor = UiTheme.Surface, ForeColor = UiTheme.TextPrimary, DrawMode = DrawMode.OwnerDrawFixed, AccessibleName = StudioText("Available widgets", "Διαθέσιμα widgets") };
        var details = new Label { Name = "widget-catalog-details", AutoSize = true, MaximumSize = new Size(680, 0), ForeColor = UiTheme.TextSecondary, UseMnemonic = false };
        var filter = new TextBox { Name = "widget-catalog-search", Width = 260, MaxLength = 120, PlaceholderText = StudioText("Search widgets", "Αναζήτηση widgets"), AccessibleName = StudioText("Search widgets", "Αναζήτηση widgets") };
        var source = new ComboBox { Width = 150, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = StudioText("Widget source", "Προέλευση widget") };
        source.Items.AddRange(new object[] { StudioText("All", "Όλα"), StudioText("Bundled", "Ενσωματωμένα"), StudioText("Installed", "Εγκατεστημένα") });
        source.SelectedIndex = 0;
        WidgetCatalog.Package[] packages = [];
        var count = new Label { Name = "widget-catalog-count", AutoSize = true, ForeColor = UiTheme.TextSecondary };
        list.ItemHeight = list.LogicalToDeviceUnits(46);
        list.DpiChangedAfterParent += (_, _) => list.ItemHeight = list.LogicalToDeviceUnits(46);
        list.DrawItem += (_, e) =>
        {
            if (e.Index < 0 || e.Index >= list.Items.Count || list.Items[e.Index] is not WidgetCatalog.Package pkg) return;
            bool selected = (e.State & DrawItemState.Selected) != 0;
            bool high = SystemInformation.HighContrast;
            Color bg = selected ? (high ? SystemColors.Highlight : UiTheme.SurfaceHover) : (high ? SystemColors.Window : UiTheme.Surface);
            Color fg = selected && high ? SystemColors.HighlightText : high ? SystemColors.WindowText : UiTheme.TextPrimary;
            Color muted = high ? fg : UiTheme.TextSecondary;
            using var brush = new SolidBrush(bg);
            e.Graphics.FillRectangle(brush, e.Bounds);
            int pad = list.LogicalToDeviceUnits(9);
            int half = e.Bounds.Height / 2;
            var name = new Rectangle(e.Bounds.X + pad, e.Bounds.Y + 2, Math.Max(1, e.Bounds.Width - 2*pad), half);
            var meta = new Rectangle(name.X, e.Bounds.Y + half, name.Width, half - 2);
            var flags = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine;
            TextRenderer.DrawText(e.Graphics, (selected ? "✓  " : "") + pkg.Manifest.Name, UiTheme.FontBody, name, fg, flags);
            TextRenderer.DrawText(e.Graphics, (pkg.BuiltIn ? StudioText("Bundled", "Ενσωματωμένο") : StudioText("Installed", "Εγκατεστημένο")) +
                $" · {pkg.Manifest.Width} × {pkg.Manifest.Height} · v{pkg.Manifest.Version}", UiTheme.FontBody, meta, muted, flags);
            e.DrawFocusRectangle();
        };
        Button? openButton = null, removeButton = null;
        void UpdateSelection()
        {
            var item = list.SelectedItem as WidgetCatalog.Package;
            details.Text = item == null ? StudioText("No matching widgets.", "Δεν βρέθηκαν widgets.") :
                $"{item.Manifest.Description}{Environment.NewLine}{item.Manifest.Id} · {item.Manifest.Width} × {item.Manifest.Height} · SDK {item.Manifest.Api}";
            if (openButton != null) openButton.Enabled = item != null;
            if (removeButton != null) removeButton.Enabled = item is { BuiltIn: false };
        }
        void ApplyFilter()
        {
            string? selected = (list.SelectedItem as WidgetCatalog.Package)?.Key;
            string query = filter.Text.Trim();
            var matches = packages.Where(pkg => (source.SelectedIndex == 0 || pkg.BuiltIn == (source.SelectedIndex == 1)) &&
                (query.Length == 0 || pkg.Manifest.Name.Contains(query, StringComparison.CurrentCultureIgnoreCase) ||
                pkg.Manifest.Id.Contains(query, StringComparison.OrdinalIgnoreCase))).ToArray();
            list.BeginUpdate();
            try
            {
                list.Items.Clear(); list.Items.AddRange(matches);
                int index = Array.FindIndex(matches, pkg => pkg.Key == selected);
                if (matches.Length > 0) list.SelectedIndex = Math.Max(0, index);
                count.Text = $"{matches.Length} / {packages.Length} " + StudioText("widgets", "widgets");
                UpdateSelection();
            }
            finally { list.EndUpdate(); }
        }
        void Reload() { packages = WidgetCatalog.List(); ApplyFilter(); }
        var filters = new FlowLayoutPanel { AutoSize = true, WrapContents = true };
        filters.Controls.AddRange([filter, source]); catalog.Controls.Add(filters);
        filter.TextChanged += (_, _) => ApplyFilter();
        source.SelectedIndexChanged += (_, _) => ApplyFilter();
        list.SelectedIndexChanged += (_, _) => UpdateSelection();
        catalog.Controls.Add(count);
        catalog.Controls.Add(list);
        catalog.Controls.Add(details);
        var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = true };
        openButton = StudioButton(StudioText("Open widget", "Άνοιγμα widget"), () =>
        {
            if (list.SelectedItem is not WidgetCatalog.Package package) return;
            var area = Screen.FromControl(this).WorkingArea;
            WidgetHostEngine.Instance.RequestWidget(package.Key, area.Left + 40, area.Top + 60, package.Manifest.Width, package.Manifest.Height);
        }, 165, true);
        openButton.Name = "widget-catalog-open";
        actions.Controls.Add(openButton);
        actions.Controls.Add(StudioButton(StudioText("Install ZIP…", "Εγκατάσταση ZIP…"), () =>
        {
            using var file = new OpenFileDialog { Filter = "Widget ZIP (*.zip)|*.zip", CheckFileExists = true };
            if (file.ShowDialog(this) != DialogResult.OK) return;
            try { WidgetCatalog.Install(file.FileName); Reload(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException)
            { MessageBox.Show(this, ex.Message, catalog.Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }, 175));
        removeButton = StudioButton(StudioText("Remove widget", "Κατάργηση widget"), () =>
        {
            if (list.SelectedItem is not WidgetCatalog.Package { BuiltIn: false } package) return;
            ApplySetting(package.Manifest.Name, () =>
            {
                WidgetHostEngine.Instance.CloseWidget(package.Key);
                WidgetCatalog.Remove(package);
                Reload();
            });
        }, 165);
        removeButton.Name = "widget-catalog-remove";
        actions.Controls.Add(removeButton);
        actions.Controls.Add(StudioButton(StudioText("SDK guide", "Οδηγός SDK"), () =>
        {
            var guide = Path.Combine(AppContext.BaseDirectory, "widget-sdk", "README.md");
            if (File.Exists(guide)) ShowTextDialog("Opsis Widget SDK", StudioText("Package format and examples", "Μορφή πακέτου και παραδείγματα"), File.ReadAllText(guide));
        }, 145));
        catalog.Controls.Add(actions);
        Reload();
    }
}
