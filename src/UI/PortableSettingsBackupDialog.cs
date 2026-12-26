using MotionDesk.Services;

namespace MotionDesk.UI;

/// <summary>Portable backup selection and authentication only; existing
/// RecoverySnapshotReviewDialog and RecoveryHub remain the restore owner.</summary>
internal sealed class PortableSettingsBackupDialog : AppDialog
{
    private sealed record Choice(string? Id,string Caption)
    {
        public override string ToString()=>Caption;
    }
    private static string T(string en,string el)=>MainWindow.StudioText(en,el);
    internal OpsisRecoveryHub.SnapshotManifest? ImportedSnapshot {get;private set;}

    internal PortableSettingsBackupDialog(bool importing,IReadOnlyList<OpsisRecoveryHub.SnapshotManifest>? snapshots=null,
        bool differential=false)
    {
        Name="portable-backup-dialog";
        Text=differential?(importing?T("Import differential backup","Εισαγωγή διαφορικού backup"):
            T("Export differential backup","Εξαγωγή διαφορικού backup")):
            importing?T("Import encrypted backup","Εισαγωγή κρυπτογραφημένου backup"):
            T("Export encrypted backup","Εξαγωγή κρυπτογραφημένου backup");
        string extension=differential?OpsisRecoveryHub.DifferentialBackupExtension:OpsisRecoveryHub.PortableBackupExtension;
        StartPosition=FormStartPosition.CenterParent;ClientSize=new Size(740,540);MinimumSize=new Size(590,480);
        AutoScaleMode=AutoScaleMode.Dpi;ShowInTaskbar=false;MinimizeBox=false;MaximizeBox=false;
        Font=UiTheme.FontBody;
        bool hc=SystemInformation.HighContrast;
        BackColor=hc?SystemColors.Window:UiTheme.PageBackground;
        ForeColor=hc?SystemColors.WindowText:UiTheme.TextPrimary;
        // Bottom-docked terminal controls are independent of editor auto-scroll.
        // A percent/absolute TableLayout row fed by a temporarily collapsed
        // label can otherwise consume all available height and never recover.
        // One native layout owner. Fixed-height terminal rows cannot inherit
        // stale manually assigned child bounds when the dialog grows.
        var body=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(12),
            ColumnCount=1,RowCount=4,AutoSize=false,Margin=Padding.Empty};
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        body.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        body.RowStyles.Add(new RowStyle(SizeType.Absolute,42));
        body.RowStyles.Add(new RowStyle(SizeType.Absolute,0));
        body.RowStyles.Add(new RowStyle(SizeType.Absolute,36));
        var scroll=new Panel{Dock=DockStyle.Fill,Margin=Padding.Empty,AutoScroll=true,Name="portable-content"};
        var content=new TableLayoutPanel{Dock=DockStyle.Top,AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,ColumnCount=1};
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        var labels=new List<Label>();
        Label Line(string name,string text,bool heading=false)
        {
            var label=new Label{Name=name,AutoSize=true,MaximumSize=new Size(680,0),Text=text,UseMnemonic=false,
                Font=heading?UiTheme.FontHeading:UiTheme.FontBody,Margin=new Padding(3,5,3,3)};
            labels.Add(label);return label;
        }
        void Add(Control control)
        {
            int row=content.RowCount++;
            content.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            content.Controls.Add(control,0,row);
        }
        Add(Line("portable-title",Text,true));
        Add(Line("portable-scope",importing?
            T("Only import backups you trust. Authentication stages an ordinary, unencrypted local snapshot; no settings are applied until you separately review and confirm the restore.",
                "Εισήγαγε μόνο αντίγραφα που εμπιστεύεσαι. Ο έλεγχος δημιουργεί απλό, μη κρυπτογραφημένο τοπικό αντίγραφο· καμία ρύθμιση δεν εφαρμόζεται πριν από ξεχωριστό έλεγχο και επιβεβαίωση.") :
            T("The exported file is encrypted. A new backup also creates an unencrypted local snapshot of saved settings. Keep the passphrase safely: it cannot be recovered. Existing archive files are never overwritten.",
                "Το εξαγόμενο αρχείο κρυπτογραφείται. Νέο backup δημιουργεί επίσης μη κρυπτογραφημένο τοπικό αντίγραφο των αποθηκευμένων ρυθμίσεων. Φύλαξε τον κωδικό: δεν μπορεί να ανακτηθεί. Δεν αντικαθίστανται υπάρχοντα αρχεία backup.")));
        if(differential)Add(Line("portable-differential-note",T(
            "Keep the exact full .opsisbackup and the .opsisdelta together. Both use the same passphrase. Missing base files are not deletion requests.",
            "Φύλαξε μαζί το ακριβές πλήρες .opsisbackup και το .opsisdelta. Χρησιμοποιούν τον ίδιο κωδικό. Η απουσία αρχείων βάσης δεν αποτελεί εντολή διαγραφής.")));
        var source=new ComboBox{Name="portable-source",DropDownStyle=ComboBoxStyle.DropDownList,Dock=DockStyle.Fill,
            AccessibleName=T("Backup source","Πηγή αντιγράφου"),MaxDropDownItems=12};
        if(!importing)
        {
            var sourceNote=Line("portable-source-note","");
            Add(Line("portable-source-label",T("Backup source","Πηγή αντιγράφου")));
            source.Items.Add(new Choice(null,T("Create a new local settings snapshot","Δημιουργία νέου τοπικού αντιγράφου")));
            foreach(var item in snapshots??Array.Empty<OpsisRecoveryHub.SnapshotManifest>())
                source.Items.Add(new Choice(item.Id,item.CreatedUtc.ToLocalTime().ToString("g")+" · "+item.Files.Count+" · "+item.Reason));
            Add(source);Add(sourceNote);
            source.SelectedIndexChanged+=(_,_)=>sourceNote.Text=source.SelectedItem is Choice choice&&choice.Id!=null
                ?T("Selected ID: ","Επιλεγμένο ID: ")+choice.Id:T("Saved settings, DeskStrip and named workspaces.","Αποθηκευμένες ρυθμίσεις, DeskStrip και ονομασμένα Workspace Profiles.");
            source.SelectedIndex=0;
        }
        var basePath=new TextBox{Name="portable-base-path",ReadOnly=true,Dock=DockStyle.Fill,
            AccessibleName=T("Exact full backup base","Ακριβές πλήρες backup βάσης")};
        var baseBrowse=new Button{Name="portable-base-browse",Text=T("Browse…","Αναζήτηση…"),AutoSize=true};
        if(differential)
        {
            Add(Line("portable-base-label",T("Exact full backup (.opsisbackup)","Ακριβές πλήρες backup (.opsisbackup)")));
            var baseRow=new TableLayoutPanel{ColumnCount=2,RowCount=1,Dock=DockStyle.Fill,AutoSize=true,Margin=Padding.Empty};
            baseRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));baseRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            baseRow.Controls.Add(basePath,0,0);baseRow.Controls.Add(baseBrowse,1,0);Add(baseRow);
            baseBrowse.Click+=(_,_) =>
            {
                using var picker=new OpenFileDialog{Filter=T("OPSIS full backup","Πλήρες backup OPSIS")+" (*.opsisbackup)|*.opsisbackup",CheckFileExists=true,Multiselect=false};
                if(picker.ShowDialog(this)==DialogResult.OK)basePath.Text=picker.FileName;
            };
        }
        Add(Line("portable-path-label",differential?(importing?T("Differential file (.opsisdelta)","Διαφορικό αρχείο (.opsisdelta)"):
            T("New differential file (.opsisdelta)","Νέο διαφορικό αρχείο (.opsisdelta)")):
            importing?T("Encrypted backup file","Κρυπτογραφημένο αρχείο backup"):T("New destination file","Νέο αρχείο προορισμού")));
        var path=new TextBox{Name="portable-path",ReadOnly=true,Dock=DockStyle.Fill,
            AccessibleName=importing?T("Backup file path","Διαδρομή αρχείου backup"):T("Destination path","Διαδρομή προορισμού")};
        var browse=new Button{Name="portable-browse",Text=T("Browse…","Αναζήτηση…"),AutoSize=true};
        var fileRow=new TableLayoutPanel{ColumnCount=2,RowCount=1,Dock=DockStyle.Fill,AutoSize=true,Margin=Padding.Empty};
        fileRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));fileRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        fileRow.Controls.Add(path,0,0);fileRow.Controls.Add(browse,1,0);Add(fileRow);
        string filter=(differential?T("OPSIS differential backup","Διαφορικό backup OPSIS"):
            T("OPSIS encrypted backup","Κρυπτογραφημένο backup OPSIS"))+" (*"+extension+")|*"+extension;
        browse.Click+=(_,_) =>
        {
            if(importing)
            {
                using var picker=new OpenFileDialog{Filter=filter,CheckFileExists=true,Multiselect=false};
                if(picker.ShowDialog(this)==DialogResult.OK)path.Text=picker.FileName;
            }
            else
            {
                using var picker=new SaveFileDialog{Filter=filter,DefaultExt=extension.TrimStart('.'),AddExtension=true,
                    CheckPathExists=true,OverwritePrompt=false,FileName="OPSIS-settings-"+DateTime.Now.ToString("yyyyMMdd")+extension};
                if(picker.ShowDialog(this)==DialogResult.OK)path.Text=picker.FileName;
            }
        };
        TextBox Password(string name,string accessible)=>new(){Name=name,Dock=DockStyle.Fill,
            UseSystemPasswordChar=true,MaxLength=128,AccessibleName=accessible};
        string passwordLabel=T("Passphrase (12–128 characters)","Κωδικός πρόσβασης (12–128 χαρακτήρες)");
        var pass=Password("portable-password",passwordLabel);
        var confirm=Password("portable-confirm",T("Repeat passphrase","Επανάληψη κωδικού"));
        Add(Line("portable-password-label",passwordLabel));Add(pass);
        if(!importing){Add(Line("portable-confirm-label",confirm.AccessibleName!));Add(confirm);}
        var status=Line("portable-status",T("Choose a file and enter the passphrase.","Επίλεξε αρχείο και πληκτρολόγησε τον κωδικό."));
        status.AccessibleName=T("Backup operation status","Κατάσταση αντιγράφου");
        // Result/status remains outside the scrollable editor at every size.
        // A Panel's docking ignores Margin; retain the same visual insets
        // as label padding so measured text and painting use the same bounds.
        status.Padding=new Padding(3,8,3,5);
        status.Margin=Padding.Empty;
        labels.Remove(status);
        status.AutoSize=false;status.Dock=DockStyle.Fill;status.MaximumSize=Size.Empty;
        status.Height=42;
        status.TextAlign=ContentAlignment.TopLeft;
        var progress=new ProgressBar{Name="portable-progress",Dock=DockStyle.Fill,Margin=Padding.Empty,Height=12,Style=ProgressBarStyle.Marquee,
            MarqueeAnimationSpeed=0,Visible=false,AccessibleName=T("Backup operation in progress","Επεξεργασία αντιγράφου")};
        // One deterministic native footer row: unused space, action, close.
        // Flow wrapping can briefly retain the old caption's geometry when
        // an asynchronous import changes both button captions.
        var footer=new TableLayoutPanel{Name="portable-footer",Dock=DockStyle.Fill,Margin=Padding.Empty,
            AutoSize=false,ColumnCount=3,RowCount=1,RightToLeft=RightToLeft.No,
            GrowStyle=TableLayoutPanelGrowStyle.FixedSize};
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        footer.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        var close=new Button{Name="portable-close",Text=T("Cancel","Ακύρωση"),AutoSize=true,
            Anchor=AnchorStyles.Right,DialogResult=DialogResult.Cancel};
        var action=new Button{Name="portable-action",AutoSize=true,Enabled=false,CausesValidation=false,
            Anchor=AnchorStyles.Right,
            Text=importing?T("Authenticate and stage","Έλεγχος και εισαγωγή"):T("Export encrypted file","Εξαγωγή κρυπτογραφημένου αρχείου")};
        footer.Controls.Add(action,1,0);footer.Controls.Add(close,2,0);
        // Native table owns every child width and position. Only row heights
        // are measured, and the terminal rows never depend on their prior bounds.
        scroll.Controls.Add(content);
        body.Controls.Add(scroll,0,0);
        body.Controls.Add(status,0,1);
        body.Controls.Add(progress,0,2);
        body.Controls.Add(footer,0,3);
        Controls.Add(body);
        CancelButton=close;
        bool busy=false,completed=false;
        bool fittingStatus=false;
        void FitStatus()
        {
            if(fittingStatus||body.IsDisposed)return;
            fittingStatus=true;
            try
            {
                int width=body.ClientSize.Width-body.Padding.Horizontal;
                if(width<=0)return;
                int textWidth=Math.Max(1,width-status.Padding.Horizontal-4);
                int measured=TextRenderer.MeasureText(status.Text,status.Font,new Size(textWidth,32767),
                    TextFormatFlags.WordBreak|TextFormatFlags.NoPrefix|TextFormatFlags.TextBoxControl).Height;
                int statusHeight=Math.Max(status.Font.Height*2+8,measured+status.Font.Height+8)+status.Padding.Vertical;
                // The footer is a single native row: use its children's
                // actual preferred heights, not the previous container height.
                int footerHeight=footer.Controls.Cast<Control>().Max(c=>c.GetPreferredSize(Size.Empty).Height+c.Margin.Vertical)+footer.Padding.Vertical;
                int progressHeight=progress.Visible?Math.Max(12,DeviceDpi*12/96):0;
                if(body.RowStyles[1].Height!=statusHeight)body.RowStyles[1].Height=statusHeight;
                if(body.RowStyles[2].Height!=progressHeight)body.RowStyles[2].Height=progressHeight;
                if(body.RowStyles[3].Height!=footerHeight)body.RowStyles[3].Height=footerHeight;
                int labelWidth=Math.Max(180,width-SystemInformation.VerticalScrollBarWidth-12);
                foreach(var label in labels)if(label.MaximumSize.Width!=labelWidth)label.MaximumSize=new Size(labelWidth,0);
                body.PerformLayout();
                footer.PerformLayout();
                content.PerformLayout();
            }
            finally{fittingStatus=false;}
        }
        void Status(string text){status.Text=text;status.AccessibleDescription=text;FitStatus();}
        bool fitQueued=false;
        void FitAfterResize()
        {
            FitStatus();
            if(fitQueued||IsDisposed||Disposing||!IsHandleCreated)return;
            fitQueued=true;
            try
            {
                BeginInvoke(new Action(() =>
                {
                    fitQueued=false;
                    if(!IsDisposed&&!Disposing)FitStatus();
                }));
            }
            catch(InvalidOperationException){fitQueued=false;}
        }
        body.ClientSizeChanged+=(_,_)=>FitAfterResize();
        // Form-level resize is a second entry to the same coalesced measurement,
        // not a second geometry owner. Native table layout updates child widths.
        SizeChanged+=(_,_)=>FitAfterResize();
        status.FontChanged+=(_,_)=>FitAfterResize();
        action.TextChanged+=(_,_)=>FitAfterResize();
        close.TextChanged+=(_,_)=>FitAfterResize();
        progress.VisibleChanged+=(_,_)=>FitAfterResize();
        Shown+=(_,_)=>FitAfterResize();
        bool Ready()=>!string.IsNullOrWhiteSpace(path.Text)&&
            Path.GetExtension(path.Text).Equals(extension,StringComparison.OrdinalIgnoreCase)&&
            (!differential||(!string.IsNullOrWhiteSpace(basePath.Text)&&
                Path.GetExtension(basePath.Text).Equals(OpsisRecoveryHub.PortableBackupExtension,StringComparison.OrdinalIgnoreCase)))&&
            OpsisRecoveryHub.ValidPortablePassword(pass.Text)&&(importing||pass.Text==confirm.Text)&&
            (importing||source.SelectedItem is Choice);
        void ValidateInputs()
        {
            if(busy||completed)return;
            action.Enabled=Ready();
            if(!importing&&confirm.TextLength>0&&pass.Text!=confirm.Text)
                Status(T("Passphrases do not match.","Οι κωδικοί δεν συμφωνούν."));
            else Status(differential?T("Choose the exact full base, differential file and passphrase.","Επίλεξε το ακριβές πλήρες backup, το διαφορικό αρχείο και τον κωδικό."):
                T("Choose a file and enter the passphrase.","Επίλεξε αρχείο και πληκτρολόγησε τον κωδικό."));
        }
        path.TextChanged+=(_,_)=>ValidateInputs();pass.TextChanged+=(_,_)=>ValidateInputs();
        if(differential)basePath.TextChanged+=(_,_)=>ValidateInputs();
        if(!importing){confirm.TextChanged+=(_,_)=>ValidateInputs();source.SelectedIndexChanged+=(_,_)=>ValidateInputs();}
        void SetBusy(bool value)
        {
            // Keep reentrant TextChanged/validation events suppressed until
            // every editor and button has reached the new state.
            busy=true;action.Enabled=false;
            progress.Visible=value;progress.MarqueeAnimationSpeed=value?30:0;
            browse.Enabled=pass.Enabled=!value&&!completed;
            close.Enabled=!value;
            if(differential)baseBrowse.Enabled=!value&&!completed;
            if(!importing){source.Enabled=confirm.Enabled=!value&&!completed;}
            busy=value;
            action.Enabled=!value&&(completed?importing:Ready());
        }
        FormClosing+=(_,e)=>{if(busy&&e.CloseReason==CloseReason.UserClosing)e.Cancel=true;};
        action.Click+=async(_,_) =>
        {
            if(busy)return;
            if(completed)
            {
                if(importing&&ImportedSnapshot!=null){DialogResult=DialogResult.OK;Close();}
                return;
            }
            if(!Ready())return;
            string file=path.Text,secret=pass.Text,baseFile=basePath.Text;
            string? id=(source.SelectedItem as Choice)?.Id;
            OpsisRecoveryHub.DifferentialBackupResult? deltaResult=null;
            SetBusy(true);
            pass.Clear();if(!importing)confirm.Clear();
            Status(T("Authenticating and verifying files…","Έλεγχος κωδικού και ακεραιότητας αρχείων…"));
            string? outcome=null;
            try
            {
                var result=await Task.Run(()=>
                {
                    if(importing)return differential?OpsisRecoveryHub.ImportDifferentialSnapshot(baseFile,file,secret):
                        OpsisRecoveryHub.ImportEncryptedSnapshot(file,secret);
                    if(File.Exists(file)||Directory.Exists(file))throw new IOException("Destination already exists.");
                    var snapshot=id==null?OpsisRecoveryHub.SnapshotManualSettings():null;
                    if(differential)deltaResult=OpsisRecoveryHub.ExportDifferentialSnapshot(id??snapshot!.Id,baseFile,file,secret);
                    else OpsisRecoveryHub.ExportEncryptedSnapshot(id??snapshot!.Id,file,secret);
                    return snapshot;
                });
                if(IsDisposed||Disposing)return;
                completed=true;
                close.Text=T("Close","Κλείσιμο");
                if(importing)
                {
                    ImportedSnapshot=result;
                    action.Text=T("Review imported snapshot","Έλεγχος εισαχθέντος αντιγράφου");
                    outcome=T("Authenticated; staged locally. No settings have been applied. Files: ","Επαληθεύτηκε και αποθηκεύτηκε τοπικά. Δεν εφαρμόστηκαν ρυθμίσεις. Αρχεία: ")+result!.Files.Count;
                }
                else if(deltaResult is {} delta)
                    outcome=T("Differential exported. Changed: ","Εξήχθη διαφορικό backup. Αλλαγμένα: ")+delta.ChangedFiles+
                        T(" · Reused: "," · Από τη βάση: ")+delta.ReusedFiles+
                        T(" · Omitted: "," · Εκτός αντιγράφου: ")+delta.OmittedBaseFiles+
                        Environment.NewLine+T("Keep the exact full base and passphrase.","Φύλαξε το ακριβές πλήρες backup και τον κωδικό.");
                else outcome=T("Encrypted file exported. Keep the passphrase separately.","Το κρυπτογραφημένο αρχείο εξήχθη. Φύλαξε τον κωδικό χωριστά.");
            }
            catch(Exception ex)
            {
                if(IsDisposed||Disposing)return;
                // Do not log paths, passwords or decrypted content.
                RotatingLogger.Write("Portable backup operation failed: "+ex.GetType().Name);
                outcome=ex is InvalidDataException&&differential?
                    T("Could not validate the exact full base, differential file or passphrase.","Αποτυχία ελέγχου του ακριβούς πλήρους backup, του διαφορικού αρχείου ή του κωδικού."):
                    ex is InvalidDataException&&importing?
                    T("Could not authenticate or validate this backup. Check the passphrase and file.","Αποτυχία ελέγχου αντιγράφου. Έλεγξε τον κωδικό και το αρχείο."):
                    ex is IOException||ex is UnauthorizedAccessException?
                    T("File operation failed. Choose an accessible new destination or check the source.","Αποτυχία αρχείου. Έλεγξε την πηγή ή επίλεξε νέο προσβάσιμο προορισμό."):
                    T("Backup operation failed. No live settings were restored.","Η διαδικασία απέτυχε. Δεν επαναφέρθηκαν ενεργές ρυθμίσεις.");
            }
            finally
            {
                secret="";
                if(!IsDisposed&&!Disposing)
                {
                    SetBusy(false);
                    if(!completed&&pass.CanFocus)pass.Focus();
                    // Publish terminal text only after controls are ready.
                    // WinForms layout/focus callbacks can pump nested events;
                    // a visible error must never advertise a premature retry.
                    if(outcome!=null)Status(outcome);
                }
            }
        };
        Disposed+=(_,_)=>{if(importing){source.Dispose();confirm.Dispose();}if(!differential){basePath.Dispose();baseBrowse.Dispose();}};
        ValidateInputs();
    }
}
