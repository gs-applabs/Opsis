using MotionDesk.Appearance;
using MotionDesk.Services;

namespace MotionDesk.UI;

public sealed partial class MainWindow
{
    // Personalization: one tile per older Windows. Each sets every related option at once; "as before" puts them back.
    private void AddEraCard(Control panel)
    {
        var card = AddCardSection(panel, StudioText("Older Windows experience", "Εμπειρία παλιότερων Windows"));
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

    private void ApplyEra(string era)
    {
        if (MessageBox.Show(this, StudioText(
                "Set up the Windows " + era + " experience?\n\nStart menu, taskbar look, icons and clock, alignment, theme and accent colour, window title bars and toolbar, Explorer options, the full right-click menu and the background change. Your current settings are saved first.",
                "Να στηθεί η εμπειρία των Windows " + era + ";\n\nΑλλάζουν: μενού Έναρξη, όψη, εικονίδια και ρολόι της γραμμής εργασιών, στοίχιση, θέμα και χρώμα έμφασης, γραμμές τίτλου και εργαλειοθήκη των παραθύρων, ρυθμίσεις Εξερεύνησης, πλήρες μενού δεξιού κλικ και φόντο. Οι σημερινές σου ρυθμίσεις αποθηκεύονται πρώτα."),
            "Opsis", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
        RunEra(() => EraExperience.Apply(era, AppearanceService.Instance.Engine, new RealWallpaper(), EraWindows()));
    }

    private void RestoreEra()
    {
        if (MessageBox.Show(this, StudioText("Put back the settings saved before the older Windows experience?", "Να επανέλθουν οι ρυθμίσεις που είχες πριν;"),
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
            var text = failed.Count == 0
                ? StudioText("Done. The right-click menu and the window toolbar change after Explorer restarts.", "Έγινε. Το μενού δεξιού κλικ και η εργαλειοθήκη των παραθύρων αλλάζουν μετά από επανεκκίνηση της Εξερεύνησης.")
                : StudioText("Done, except:\n", "Έγινε, εκτός από:\n") + string.Join("\n", failed);
            if (MessageBox.Show(this, text + "\n\n" + StudioText("Restart Explorer now?", "Να γίνει τώρα επανεκκίνηση της Εξερεύνησης;"),
                    "Opsis", MessageBoxButtons.YesNo, MessageBoxIcon.Information, MessageBoxDefaultButton.Button2) == DialogResult.Yes)
                _ = WindowsSystemSettings.RestartExplorerAsync();
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "Opsis", MessageBoxButtons.OK, MessageBoxIcon.Error); }
        _lastPageKey = null;
        BeginInvoke(new Action(() => { if (!IsDisposed && _currentPageKey == "Personalization") SafeBuildPage("Personalization", ShowPersonalization); }));
    }
}
