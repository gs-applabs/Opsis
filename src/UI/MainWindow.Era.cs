using MotionDesk.Appearance;
using MotionDesk.Services;

namespace MotionDesk.UI;

public sealed partial class MainWindow
{
    // Personalization: one tile per older Windows. Each sets every related option at once; "as before" puts them back.
    private void AddEraCard(Control panel)
    {
        AddShellPickerCard(panel);
        var card = AddCardSection(panel, StudioText("Native Windows appearance (advanced)", "Εγγενής εμφάνιση Windows (προχωρημένες ρυθμίσεις)"));
        var now = EraExperience.Current;
        AddText(card, (now is null
                ? StudioText("One click sets Start menu, taskbar, colours, window title bars, Explorer, right-click menu and background together.",
                    "Με ένα κλικ ρυθμίζονται μαζί μενού Έναρξη, γραμμή εργασιών, χρώματα, γραμμές τίτλου, Εξερεύνηση, δεξί κλικ και φόντο.")
                : StudioText("In force: Windows ", "Σε ισχύ: Windows ") + now + ".") + " " +
            StudioText("Your own settings are saved and can be put back. Backgrounds are Opsis' own drawings.",
                "Οι δικές σου ρυθμίσεις αποθηκεύονται και επανέρχονται. Τα φόντα είναι σχέδια του Opsis."));
        var buttons = EraExperience.Eras.Select(era => ((era == now ? "✓ " : "") + "Windows " + era,
            (EventHandler)((_, _) => ApplyEra(era)))).ToList();
        if (now is not null) buttons.Add((StudioText("Back to my settings", "Όπως πριν"), (_, _) => RestoreEra()));
        AddButtonGrid(card, buttons.ToArray());
    }

    private void AddShellPickerCard(Control panel)
    {
        var picker = AddCardSection(panel, StudioText("Shell Picker", "Επιλογή Shell"));
        AddText(picker, StudioText("Apply a coordinated OPSIS shell from one place. All supported visual dependencies are saved together, regardless of tab.",
            "Εφάρμοσε ενιαίο Shell OPSIS. Όλες οι υποστηριζόμενες ρυθμίσεις εμφάνισης αποθηκεύονται μαζί ανεξάρτητα από την καρτέλα."));
        AddButtonGrid(picker,(StudioText("Choose shell", "Επιλογή Shell"), (_,_) =>
        {
            try
            {
                if (!ShellPickerForm.Open(this)) return;
                _lastPageKey=null;
                BeginInvoke(new Action(() => { if (!IsDisposed && _pageBuilders.TryGetValue(_currentPageKey,out var build)) build(); }));
            }
            catch (Exception ex) { MessageBox.Show(this,ex.Message,"Shell Picker",MessageBoxButtons.OK,MessageBoxIcon.Error); }
        }));
    }

    private void ApplyEra(string era)
    {
        if (MessageBox.Show(this, StudioText(
                "Set up the Windows " + era + " experience?\n\nStart menu, taskbar look, icons and clock, alignment, theme and accent colour, window title bars and toolbar, Explorer options, the full right-click menu and the background change. Your current settings are saved first.\n\nExplorer restarts once, so open File Explorer windows close.",
                "Να στηθεί η εμπειρία των Windows " + era + ";\n\nΑλλάζουν: μενού Έναρξη, όψη, εικονίδια και ρολόι της γραμμής εργασιών, στοίχιση, θέμα και χρώμα έμφασης, γραμμές τίτλου και εργαλειοθήκη των παραθύρων, ρυθμίσεις Εξερεύνησης, πλήρες μενού δεξιού κλικ και φόντο. Οι σημερινές σου ρυθμίσεις αποθηκεύονται πρώτα.\n\nΗ Εξερεύνηση κάνει μία επανεκκίνηση, οπότε τα ανοιχτά παράθυρα αρχείων κλείνουν."),
            "Opsis", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        RunEra(() => EraExperience.Apply(era, AppearanceService.Instance.Engine, new RealWallpaper(), EraWindows()));
    }

    private void RestoreEra()
    {
        if (MessageBox.Show(this, StudioText("Put back the settings saved before the older Windows experience?\n\nExplorer restarts once, so open File Explorer windows close.",
                "Να επανέλθουν οι ρυθμίσεις που είχες πριν;\n\nΗ Εξερεύνηση κάνει μία επανεκκίνηση, οπότε τα ανοιχτά παράθυρα αρχείων κλείνουν."),
            "Opsis", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        RunEra(() => EraExperience.Restore(AppearanceService.Instance.Engine, new RealWallpaper(), EraWindows()));
    }

    private static EraExperience.Windows EraWindows()
    {
        var service = AppearanceService.Instance;
        return new(() => service.Settings.Effects, effects => { service.Settings.Effects = effects; service.SaveSettings(); service.ApplyEffects(); });
    }

    private void RunEra(Func<List<string>> change)
    {
        // An isolated data folder (tests) must never change the real Windows.
        if (AppearanceService.IsolatedRun) { ShowStatus(StudioText("Not available in an isolated test run.", "Δεν εκτελείται σε απομονωμένη δοκιμή."), StatusKind.Info); return; }
        try
        {
            var failed = change();
            if (failed.Count > 0)
                MessageBox.Show(this, StudioText("Done, except:\n", "Έγινε, εκτός από:\n") + string.Join("\n", failed), "Opsis", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            // Without a restart Explorer keeps old colours, or an empty taskbar, on some builds; the menu and toolbar need it anyway.
            _ = WindowsSystemSettings.RestartExplorerAsync();
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        _lastPageKey = null;
        BeginInvoke(new Action(() => { if (!IsDisposed && _currentPageKey == "Personalization") SafeBuildPage("Personalization", ShowPersonalization); }));
    }
}
