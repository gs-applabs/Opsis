# OPSIS 3.0.0.3620 — corrective development candidate

## Διορθώσεις έναντι 3.0.0.3600

- Επαναφορά ενεργειών ελέγχου, λήψης και εγκατάστασης ενημερώσεων στο About, με πρόοδο, ακύρωση και σημειώσεις έκδοσης.
- Βελτίωση αυτόματων ειδοποιήσεων και αναγνώρισης εξαρτήσεων.
- Ασφαλέστερη προετοιμασία ενημερώσεων προσθέτων και σαφής κατάσταση εγκατεστημένων προσθέτων, χωρίς δεύτερο μηχανισμό.
- Διορθώσεις στο ιστορικό εντολών, στην ταυτόχρονη μετατροπή WMV και στην εξαγωγή αρχείων.
- Αποκλεισμός του παλαιού Appearance πριν από την έγκριση ή τη φόρτωση, με καταγραφή και regression test.

## Release identity

`Version.props` is the canonical source of 3.0.0.3620. The compiled assembly, About/Help/history, updater, installer and exact-source CI must agree. Plugin ABI and shared-library versions are independent and unchanged. 3.0.0.3600 remains the published baseline; 3.6.0.3750 remains the independent next development line.

**Status:** source candidate only. Prior 3600 CI is not 3620 release certification; new exact-head gates are required before publication.
