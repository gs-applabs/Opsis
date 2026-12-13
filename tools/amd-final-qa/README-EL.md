# OPSIS — AMD PC / τελική φυσική πιστοποίηση

## Εκκίνηση

1. Κατέβασε το ακριβές source ZIP από το commit που περιέχει αυτόν τον φάκελο. Αποσυμπίεσε σε νέο τοπικό φάκελο σε σταθερό δίσκο, εκτός Program Files και εκτός συνδεδεμένων/junction φακέλων.
2. Άνοιξε `tools/amd-final-qa/START-AMD-QA.bat` με διπλό κλικ, **όχι ως διαχειριστής**. Δεν αλλάζει ExecutionPolicy, δεν εγκαθιστά τίποτα και δεν κατεβάζει SDK/drivers. Αν η πολιτική PowerShell αρνείται την εκτέλεση, σταμάτησε.
3. Επιλογή 1: προφίλ υλικού, AMD GPU/driver, Windows build, CPU/RAM, οθόνες, .NET SDK. Δεν χρειάζεται Opsis.exe.
4. Επιλογή 2: υπάρχον πραγματικό `--run-selftest` μόνο με πλήρες αξιόπιστο published candidate Opsis.exe 3.6.0.3800 (ή 3.0.0.3600 μόνο με ρητή επιλογή baseline), SHA-256 από αξιόπιστο build/artifact και αντίστοιχο commit. Κλείσε το κανονικό OPSIS χειροκίνητα. Χρησιμοποιείται νέος OPSIS_APPDATA φάκελος και αφαιρούνται κληρονομημένες OPSIS_* μεταβλητές από το παιδί. Δεν γίνεται εγκατάσταση ή κανονική εκκίνηση desktop host. Τα τέσσερα selftests αφορούν hardware override, atomic recovery, safe-mode counter και συνθετικό wallpaper-package security fixture (όχι ανάπτυξη wallpaper).
5. Επιλογή 3: 12 δείγματα/5s του ήδη εκτελούμενου επαληθευμένου candidate, ανά workload, με private/working-set RAM, handles, GDI, USER objects και CPU ανά πυρήνα/μηχάνημα. Μη διαθέσιμο counter = null. Μόνο ολοκληρωμένα samplesValid=true χρησιμοποιούνται. Επανάλαβε για idle, Containers, DeskFlip και shell. Χρησιμοποίησε ίδιο workload και περιβάλλον για σύγκριση με baseline. Δεν γίνεται screenshot, δεν καταγράφονται τίτλοι παραθύρων, GPU counter μπορεί να λείπει. Δεν είναι μέτρηση ολόκληρης GPU ούτε απόδειξη HDR ή διαρροής.
6. Επιλογή 4: καταγραφή όσων πραγματικά παρατήρησες. Κάθε PASS/FAIL απαιτεί συγκεκριμένη σημείωση, matching binary version και αναμενόμενο SHA256. Μη δοκιμασμένο = Enter/S. VM_ONLY και HOLD μένουν NOT_TESTED. Κράτησε το `gate-matrix.json` ως αναλυτικό οδηγό όλων των G01-G23.

Για DeskFlip χρησιμοποίησε επίσης τον υπάρχοντα λεπτομερή οδηγό `docs/DESKFLIP-ACCEPTANCE-EL.md` και `tools/record-deskflip-acceptance.bat`. Ο recorder δεν εκτελεί το OPSIS. Για G01/G15 μόνο επιβεβαιωμένες αναστρέψιμες ενέργειες σε δοκιμαστικό προφίλ· πραγματική αλλαγή lock screen/UAC/installer μόνο σε VM. Μην ανοίγεις σημαντικά ή ιδιωτικά αρχεία για δοκιμές.

## Απόκτηση candidate και υπόλοιπα αυτόματα tests

Το source ZIP **δεν είναι έτοιμο εκτελέσιμο**. Χρησιμοποίησε ακριβές published artifact από επιτυχή CI ή build από επαληθευμένο checkout του τελικού commit. Μην κάνεις upgrade του κανονικού OPSIS. Σε αναλώσιμο Windows VM με .NET 11 SDK, από καθαρό checkout του candidate, ο υπάρχων integration/RC workflow εκτελεί publish (π.χ. `dotnet publish Opsis.csproj -c Release -r win-x64 --self-contained false -o publish -p:OpsisAppVersion=3.6.0.3800`), ExperienceSmoke, ShellSmoke, TaskbarVmSmoke, RcUiSmoke και τις υπόλοιπες πύλες. Προτίμησε το CI του ακριβούς SHA. Ο έλεγχος SHA του EXE δεν πιστοποιεί μόνος του όλες τις DLLs ή την προέλευση build· χρησιμοποίησε πλήρες αξιόπιστο artifact και κράτησε το build report.

| Ανεξάρτητη δοκιμή | Υπάρχων owner / workflow |
|---|---|
| Πλήρης integration / startup / smoke | .github/workflows/3.0-integration.yml |
| Windows RC audit / UI / shell / WebView / assets | .github/workflows/3.0-rc-vm-audit.yml |
| Πόροι 3600 vs 3750 | .github/workflows/3750-resource-regression.yml |
| FLOAT / DeskStrip / Explorer restart (VM only) | .github/workflows/3750-shell-restart-vm.yml |
| 3600 → 3750 upgrade / rollback | .github/workflows/3750-installer-upgrade.yml |
| Native Containers recovery / 100 edits / shell | .github/workflows/3600-container-recovery-gate.yml |
| SDK2 worker | .github/workflows/sdk2-worker-vm.yml |
| Plugin compatibility | .github/workflows/plugin-compatibility.yml |
| Installer / legacy standard-user migration | .github/workflows/3.0-rc-installer-e2e.yml |
| Atomic crash test | tools/verify-atomic-powerloss.ps1 (VM only) |

**ΜΗΝ εκτελέσεις** σε καθημερινό υπολογιστή το `qa-r9-windows.ps1`, legacy-clean-install, `--test-container-shell` (μπορεί να τερματίσει Explorer), `--test-icons-hide-and-die`, registry/lock-screen helpers, setup/uninstaller ή E2E scripts. Η απομόνωση OPSIS_APPDATA δεν απομονώνει το μητρώο, Explorer, COM, GPU drivers ή OS. Κανένα VM-only test δεν εκτελείται από το νέο BAT. Οι παλιότερες R9 δοκιμές δεν είναι οδηγός 3600.

## Αποδεικτικά και τελικό όριο

Κάθε εκτέλεση δημιουργεί νέο RESULTS-* φάκελο δίπλα στο BAT, με `OPSIS-AMD-RESULTS.zip`. Έλεγξε το JSON πριν αποστολή. Μόνο το συγκεκριμένο report συμπιέζεται· δεν συμπιέζεται AppData, αρχεία χρήστη, screenshots, logs ή πλήρεις διαδρομές. Ο απομονωμένος selftest φάκελος παραμένει τοπικά για έλεγχο. Δεν γίνεται διαγραφή παλιών αποτελεσμάτων. Στείλε όλα τα ZIP των διαφορετικών modes, όχι το πλήρες RESULTS folder.

Η ταυτότητα source commit και αναμενόμενου digest εισάγονται από τον χειριστή· δεν αποδεικνύουν αυτόματα προέλευση. Το πρόγραμμα μπορεί να αποτύχει λόγω πολιτικής, μη διαθέσιμων counters ή ασύμβατου build. Οι μετρήσεις είναι μικρής διάρκειας και δεν υποκαθιστούν stress/endurance. Δεν υπάρχει 100% αυτόματο PASS. Όλα τα 23 groups καλύπτονται ως περιπτώσεις ελέγχου, όχι ως ολοκληρωμένες δοκιμές. Τα held Opsis.UI, wallpapers, intro/production και final add-on παραμένουν ανοικτά μέχρι την ολοκλήρωση και τελική πιστοποίηση τους. Δεν γίνεται νέα παραγωγή ούτε αλλαγή των παράλληλων έργων. Για τελικό 100% χρειάζεται πραγματικό exact final binary, όλες οι υποχρεωτικές πύλες και έγκριση έκδοσης.

## 3800 και συγκρίσεις baseline

Ο BAT ανοίγει τον ίδιο recorder με προεπιλογή 3.6.0.3800. Για baseline χρησιμοποίησε Windows PowerShell με `-TargetVersion 3.0.0.3600`. Προαιρετικά δώσε `-CandidatePath`, `-ExpectedSha256` και `-SourceCommit` από το αξιόπιστο build report· διαφορετικά παραμένουν διαδραστικές οι ερωτήσεις. Μην υπολογίζεις το αναμενόμενο hash από άγνωστο EXE. Το `Sample` δεν εκκινεί την εφαρμογή. Μόνο ο ήδη εκτελούμενος, επαληθευμένος candidate παρακολουθείται. Δεν γίνεται καταμέτρηση όλων των HWND από τους USER counters. Για G09-03/G12-04/G18-03 χρησιμοποίησε μόνο συνθετικά αρχεία και ήδη εγκατεστημένες, ανεξάρτητα επαληθευμένες εφαρμογές. Τα νέα cases είναι παρατηρήσεις 3750 και δεν υποκαθιστούν τους αντίστοιχους ελέγχους VM.

## 3800 — Claude Desktop
Χρησιμοποίησε το artifact `opsis-3800-physical-qa-development` από το επιτυχημένο CI του ακριβούς SHA. Ο έλεγχος των 57 περιπτώσεων (23 ομάδες) περιλαμβάνει 8 νέες περιπτώσεις 3800, από τις οποίες 7 φυσικές και μία HOLD Windhawk. Πριν από δοκιμές εκτέλεσε τον έλεγχο `Verify-3800Payload.ps1` του πλήρους publish με το trusted-build-report. Βλέπε CLAUDE-DESKTOP-3800.md. Μην εγκαθιστάς το development build στο κύριο σύστημα. Η πλήρης πιστοποίηση παραμένει false μέχρι ανεξάρτητη αποδοχή.
