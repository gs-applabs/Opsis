using System;
using System.Drawing;
using System.Windows.Forms;
using MotionDesk.Services;

namespace MotionDesk.UI
{
    public sealed partial class MainWindow
    {
        // Same read-only review for Gallery, Command Palette and installed receipts.
        private bool ShowReviewedTheme(AppearancePresets.Preset appearance, WeatherSceneComposer.Scene scene,
            string digest, bool allowInstall, IWin32Window? owner = null)
        {
            using var dialog = new Form
            {
                Text = StudioText("Theme review", "Έλεγχος θέματος") + " — " + appearance.Name,
                StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(780, 720),
                MinimumSize = new Size(560, 500), BackColor = UiTheme.Surface, ForeColor = UiTheme.TextPrimary,
                MinimizeBox = false
            };
            var summary = new TextBox
            {
                Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
                BackColor = UiTheme.Surface, ForeColor = UiTheme.TextPrimary, Font = UiTheme.FontBody,
                Text = appearance.Name + Environment.NewLine + "SHA-256: " + digest + Environment.NewLine +
                    StudioText("The digest checks content integrity, not publisher identity.", "Το αποτύπωμα ελέγχει την ακεραιότητα, όχι την ταυτότητα του εκδότη.") +
                    Environment.NewLine + Environment.NewLine + AppearancePresets.Preview(appearance) +
                    Environment.NewLine + Environment.NewLine + StudioText("Weather scene settings (not activated)", "Ρυθμίσεις σκηνής καιρού (μη ενεργοποιημένη)") + Environment.NewLine +
                    StudioText("Weather / time / wind: ", "Καιρός / ώρα / άνεμος: ") + scene.Weather + " / " + scene.Time + " / " + scene.Wind + Environment.NewLine +
                    StudioText("Landmark / focus: ", "Τοπόσημο / εστίαση: ") + scene.Landmark + " / " + scene.PhotoFocus + Environment.NewLine +
                    StudioText("Glass / rain (landscape / glass) / info: ", "Τζάμι / βροχή (τοπίο / τζάμι) / πληροφορίες: ") +
                    scene.Glass + " / " + scene.RainLandscape + " / " + scene.RainGlass + " / " + scene.ShowInfo
            };
            using var inlineImage = AppearancePreviewForm.RenderPreview(appearance);
            var inline = new PictureBox { Dock = DockStyle.Bottom, Height = 230, SizeMode = PictureBoxSizeMode.Zoom,
                Image = inlineImage, AccessibleName = StudioText("Appearance simulation", "Ενδεικτική εμφάνιση") };
            var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 48, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Padding = new Padding(6) };
            var close = new Button { AutoSize = true, Text = StudioText("Close", "Κλείσιμο"), DialogResult = DialogResult.Cancel };
            var graphic = new Button { AutoSize = true, Text = StudioText("Visual preview", "Γραφική προεπισκόπηση") };
            graphic.Click += (_, _) => { using var preview = new AppearancePreviewForm(appearance); preview.ShowDialog(dialog); };
            actions.Controls.Add(close);
            if (allowInstall)
            {
                var install = new Button { AutoSize = true, Text = StudioText("Install only", "Μόνο εγκατάσταση"), DialogResult = DialogResult.OK };
                actions.Controls.Add(install);
            }
            actions.Controls.Add(graphic);
            dialog.CancelButton = close;
            dialog.Controls.Add(summary);
            dialog.Controls.Add(inline);
            dialog.Controls.Add(actions);
            dialog.Shown += (_, _) => close.Focus();
            return dialog.ShowDialog(owner ?? this) == DialogResult.OK && allowInstall;
        }
    }
}
