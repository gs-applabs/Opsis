using System;
using System.Collections.Generic;

namespace MotionDesk.Services;

// Intended effects are descriptive, not live-state or certification claims.
// The canonical registry remains the sole inventory and activation authority.
public static class OpsisModulePreview
{
    private static readonly Dictionary<string, (string En, string El)> Effects = new(StringComparer.Ordinal)
    {
        ["safety.compat-guard"] = ("Compatibility review blocks unsafe new changes.", "Έλεγχος συμβατότητας πριν από επικίνδυνες αλλαγές."),
        ["safety.recovery-hub"] = ("Review a snapshot and restore supported settings.", "Έλεγχος αντιγράφου και επαναφορά υποστηριζόμενων ρυθμίσεων."),
        ["system.diagnostics"] = ("Inspect system diagnostics without changing settings.", "Προβολή διαγνωστικών χωρίς αλλαγές."),
        ["start.launcher"] = ("Organize shortcuts, tiles, folders and pins in Start Studio.", "Οργάνωση συντομεύσεων, πλακιδίων, φακέλων και pins."),
        ["start.native-preferences"] = ("Adjust supported current-user Windows Start preferences.", "Ρύθμιση υποστηριζόμενων επιλογών Έναρξης Windows."),
        ["start.shell-replacement"] = ("Full Start replacement remains planned; existing Start Studio is separate.", "Η πλήρης αντικατάσταση Έναρξης εκκρεμεί· το Start Studio είναι ξεχωριστό."),
        ["taskbar.native"] = ("Adjust supported Windows taskbar alignment and preferences.", "Ρύθμιση στοίχισης και επιλογών γραμμής εργασιών Windows."),
        ["taskbar.opsis-replacement"] = ("Opsis replacement bar with independent Start artwork.", "Γραμμή Opsis με δικό της γραφικό Έναρξης."),
        ["taskbar.designer"] = ("Review edge, size, style, floating and segmented layout.", "Προεπισκόπηση πλευράς, μεγέθους, στυλ, πλωτής/τμηματικής διάταξης."),
        ["taskbar.animation"] = ("Low-frequency active-app pulse on the Opsis bar.", "Ήπιος παλμός ενεργής εφαρμογής στη γραμμή Opsis."),
        ["explorer.native"] = ("Adjust extension visibility, hidden files and compact view.", "Ρύθμιση επεκτάσεων, κρυφών αρχείων και συμπαγούς προβολής."),
        ["explorer.advanced"] = ("Partial Explorer Studio extensions; full scope remains open.", "Μερικές επεκτάσεις Explorer Studio· το πλήρες εύρος εκκρεμεί."),
        ["explorer.context-menu"] = ("Enable or remove Opsis-owned current-user menu entries.", "Ενεργοποίηση ή αφαίρεση επιλογών δεξιού κλικ Opsis."),
        ["windows.hot-corners"] = ("Configured corner actions run after selected dwell.", "Ενέργειες γωνιών μετά την επιλεγμένη καθυστέρηση."),
        ["windows.window-rules"] = ("Approved rules place matching windows.", "Εγκεκριμένοι κανόνες τοποθετούν αντίστοιχα παράθυρα."),
        ["desktop.snap-layouts"] = ("Reviewed zones and AutoTile assist window placement.", "Ελεγμένες ζώνες και AutoTile βοηθούν την τοποθέτηση."),
        ["desktop.window-switcher"] = ("DeskFlip provides a visual window switcher.", "Το DeskFlip προσφέρει οπτική εναλλαγή παραθύρων."),
        ["desktop.spaces"] = ("Organize and restore supported workspace layouts.", "Οργάνωση και επαναφορά υποστηριζόμενων χώρων εργασίας."),
        ["desktop.multi-monitor"] = ("Associate profiles and wallpaper with each monitor.", "Σύνδεση προφίλ και wallpaper ανά οθόνη."),
        ["desktop.command-palette"] = ("Search and invoke admitted commands.", "Αναζήτηση και εκτέλεση επιτρεπόμενων εντολών."),
        ["desktop.lock-screen"] = ("Review supported lock-screen preferences.", "Έλεγχος υποστηριζόμενων ρυθμίσεων κλειδώματος."),
        ["cursor.trails"] = ("Native pointer trail follows cursor motion.", "Εγγενές ίχνος ακολουθεί την κίνηση του δείκτη."),
        ["cursor.effects"] = ("Opt-in halo or ripple appears around the pointer.", "Προαιρετικό halo ή ripple γύρω από τον δείκτη."),
        ["screensaver.native"] = ("Open supported Windows screen-saver controls.", "Άνοιγμα ρυθμίσεων προφύλαξης Windows."),
        ["screensaver.creator"] = ("Opt in to the built-in .scr host and authored scene.", "Επιλογή εγγενούς .scr και σχεδιασμένης σκηνής."),
        ["screensaver.preview"] = ("View a clock or image scene without selecting it.", "Προβολή ρολογιού ή εικόνας χωρίς ενεργοποίηση."),
        ["theme.appearance-presets"] = ("Review saved appearance changes before applying.", "Έλεγχος αποθηκευμένων αλλαγών εμφάνισης πριν την εφαρμογή."),
        ["theme.icon-atlas"] = ("Supported role packs and folder colors, with recovery.", "Πακέτα εικονιδίων και χρώματα φακέλων με ανάκτηση."),
        ["theme.dynamic-accent"] = ("Opt in to wallpaper-derived accent colors.", "Προαιρετικά χρώματα έμφασης από το wallpaper."),
        ["theme.gallery-marketplace"] = ("Partial official catalog and versioned theme review/install.", "Μερικός επίσημος κατάλογος και έλεγχος/εγκατάσταση εκδόσεων."),
        ["theme.pack-export"] = ("Portable data-only appearance and weather theme bundle.", "Φορητό πακέτο δεδομένων εμφάνισης και καιρού."),
        ["wallpaper.weather"] = ("Live renderer shows supported weather conditions.", "Ζωντανή απεικόνιση υποστηριζόμενων συνθηκών καιρού."),
        ["wallpaper.scene-composer"] = ("Compose weather, hour, wind, landmark and glass options.", "Σύνθεση καιρού, ώρας, ανέμου, τοποσήμου και τζαμιού."),
        ["wallpaper.scene-rules"] = ("Approved schedules select saved weather scenes.", "Χρονοδιαγράμματα επιλέγουν αποθηκευμένες σκηνές καιρού."),
        ["wallpaper.scene-3d"] = ("Spatial overlay uses WebGL2 when supported, otherwise 2D.", "Χωρικό overlay WebGL2 όπου υποστηρίζεται, αλλιώς 2D."),
        ["wallpaper.performance"] = ("Adaptive profiles control wallpaper workload.", "Προσαρμοστικά προφίλ περιορίζουν το φορτίο wallpaper."),
        ["wallpaper.gpu-manager"] = ("Review supported GPU rendering controls.", "Έλεγχος υποστηριζόμενων επιλογών GPU."),
        ["widgets.opsis"] = ("Display saved native Opsis widgets.", "Προβολή αποθηκευμένων εγγενών widgets."),
        ["widgets.rainmeter-bridge"] = ("Advanced conversion partially implemented; no external code execution.", "Προηγμένη μετατροπή μερικώς υλοποιημένη· χωρίς εκτέλεση εξωτερικού κώδικα."),
        ["widgets.rainmeter-ini-import"] = ("Review supported data-only text/meters/images/shapes; unsupported syntax rejected.", "Έλεγχος μετατροπής κειμένου/meters/εικόνων/σχημάτων· μη υποστηριζόμενη σύνταξη απορρίπτεται."),
        ["widgets.designer"] = ("Visually edit native widget layout and style.", "Οπτική επεξεργασία εγγενούς διάταξης και στυλ widget."),
        ["widgets.layout-studio"] = ("Compose and preview native clock/date/text layouts.", "Σύνθεση και προεπισκόπηση ρολογιού/ημερομηνίας/κειμένου."),
        ["widgets.data-sources"] = ("Use supported built-in and admitted plugin feed sources.", "Υποστηριζόμενες εγγενείς πηγές και επιτρεπόμενα plugin feeds."),
        ["automation.studio"] = ("Approved rules invoke existing actions under safety policy.", "Εγκεκριμένοι κανόνες καλούν υπάρχουσες ενέργειες με ασφάλεια."),
        ["automation.profile-scheduler"] = ("Approved schedules select appearance and scene profiles.", "Χρονοδιαγράμματα επιλέγουν προφίλ εμφάνισης και σκηνών."),
        ["plugin.sdk"] = ("Review existing plugin capability and ABI boundary.", "Έλεγχος ορίου δυνατοτήτων και ABI plugin."),
        ["plugin.gallery"] = ("Browse declared contributions without executing plugin code.", "Περιήγηση δηλωμένων προσθηκών χωρίς εκτέλεση κώδικα plugin."),
        ["control.opsis-center"] = ("Central entry to existing controls and recovery.", "Ενιαία πρόσβαση σε ρυθμίσεις και ανάκτηση."),
    };
    public static bool HasEffect(string id) => Effects.ContainsKey(id);
    public static string Describe(string id, bool greek) => Effects.TryGetValue(id, out var effect)
        ? (greek ? effect.El : effect.En) : throw new ArgumentOutOfRangeException(nameof(id));
}
