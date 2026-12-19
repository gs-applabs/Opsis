using MotionDesk.Services;
using MotionDesk.Appearance;
using MotionDesk.Widgets;

namespace MotionDesk.UI;

public sealed partial class MainWindow
{
    private void AddWindowsAeroCard(Control panel)
    {
        var card=AddCardSection(panel,StudioText(WindowsAeroEffects.EnglishTitle,WindowsAeroEffects.GreekTitle));
        AddText(card,StudioText(
            "Independent window effects, not a shell or skin. Modern DWM glass/acrylic with a painted caption fallback. Not the original Vista/7 compositor.",
            "Ανεξάρτητα εφέ παραθύρων, όχι shell ή skin. Σύγχρονο DWM glass/acrylic με σχεδιασμένη εναλλακτική γραμμή τίτλου. Δεν είναι ο αυθεντικός compositor Vista/7."));
        var toggle=new CheckBox { AutoSize=true,Text=StudioText("Restore Aero glass effects","Ενεργοποίηση εφέ Aero Glass"),
            Checked=WindowsAeroEffects.Requested,Name="RestoreWindowsAero" };
        var status=new Label { AutoSize=true };
        var hostStatus=new Label{AutoSize=true,MaximumSize=new Size(550,0),AccessibleName=StudioText("DWM host observation","Κατάσταση DWM")};
        bool updating=false;
        var appearance=WindowsAeroEffects.ReadAppearance();
        Color tint=appearance.Tint;
        var preview=new AeroWindowPreview { Width=480,Height=232,AccessibleName=StudioText("Aero window appearance preview","Προεπισκόπηση εμφάνισης Aero") };
        // The shared card fitter wraps rows but does not scale a custom preview.
        // Preserve the authored scene ratio and input mapping at narrow widths.
        void FitAeroPreview()
        {
            if(preview.IsDisposed||card.IsDisposed)return;
            int room=card.ClientSize.Width-card.Padding.Horizontal-preview.Margin.Horizontal;
            if(room<=0)return;
            int width=Math.Min(room,Math.Max(1,480*preview.DeviceDpi/96));
            var size=new Size(width,Math.Max(1,(int)Math.Round(width*232d/480)));
            if(preview.Size!=size)preview.Size=size;
        }
        card.ClientSizeChanged+=(_,_)=>FitAeroPreview();
        preview.DpiChangedAfterParent+=(_,_)=>FitAeroPreview();
        var strength=new NumericUpDown { Minimum=0,Maximum=100,Value=appearance.Strength,Width=75,AccessibleName=StudioText("Tint percentage","Ποσοστό χρώματος") };
        var shine=new NumericUpDown { Minimum=0,Maximum=100,Value=appearance.Shine,Width=75,AccessibleName=StudioText("Reflection percentage","Ποσοστό αντανάκλασης") };
        var tintButton=new Button { AutoSize=true,Text=StudioText("Glass tint","Χρώμα γυαλιού") };
        var save=new Button { AutoSize=true,Text=StudioText("Apply appearance","Εφαρμογή εμφάνισης") };
        var reset=new Button { AutoSize=true,Text=StudioText("Default","Προεπιλογή") };
        var systemTint=new Button{AutoSize=true,Text=StudioText("Read Windows color","Ανάγνωση χρώματος Windows")};
        var recheckHost=new Button{AutoSize=true,Text=StudioText("Recheck DWM","Επανέλεγχος DWM")};
        var optics=new NumericUpDown{Minimum=0,Maximum=100,Value=55,Width=75,AccessibleName=StudioText("Illustrated optical effect","Ενδεικτικό οπτικό εφέ")};
        var rear=new CheckBox{AutoSize=true,Text=StudioText("Activate rear window","Ενεργό πίσω παράθυρο")};
        preview.RearActivated+=value=>rear.Checked=value;
        var nativeSample=new Button{AutoSize=true,Text=StudioText("Live Acrylic / Mica comparison","Ζωντανή σύγκριση Acrylic / Mica")};
        var eraPicker=new ComboBox{Width=120,DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName=StudioText("Preview window era","Εποχή παραθύρου προεπισκόπησης")};
        eraPicker.Items.AddRange(new object[]{"Opsis","XP","Vista","7","8","10","11"});
        eraPicker.SelectedItem=EraChromeWindow.SavedChromeStyle();
        if(eraPicker.SelectedIndex<0)eraPicker.SelectedItem="7";
        var controls=new FlowLayoutPanel { AutoSize=true,WrapContents=true,Width=580 };
        controls.Controls.Add(tintButton);controls.Controls.Add(systemTint);controls.Controls.Add(recheckHost);
        controls.Controls.Add(new Label { AutoSize=true,Text=StudioText("Tint %","Χρώμα %"),Margin=new Padding(8,7,0,0) });
        controls.Controls.Add(strength);
        controls.Controls.Add(new Label { AutoSize=true,Text=StudioText("Reflection %","Αντανάκλαση %"),Margin=new Padding(8,7,0,0) });
        controls.Controls.Add(shine); controls.Controls.Add(save); controls.Controls.Add(reset);
        controls.Controls.Add(new Label{AutoSize=true,Text=StudioText("Optical preview %","Οπτική προεπισκόπηση %"),Margin=new Padding(8,7,0,0)});
        controls.Controls.Add(optics);controls.Controls.Add(rear);controls.Controls.Add(nativeSample);
        controls.Controls.Add(new Label{AutoSize=true,Text=StudioText("Preview frame only","Πλαίσιο προεπισκόπησης"),Margin=new Padding(8,7,0,0)});controls.Controls.Add(eraPicker);
        nativeSample.Click+=(_,_)=>{using var demo=new AeroNativeMaterialSample();demo.ShowDialog(this);};
        void UpdatePreview()
        {
            preview.Configure(tint,(int)strength.Value,(int)shine.Value,toggle.Checked);
            preview.SetPreviewOptics((int)optics.Value,rear.Checked);
            preview.SetPreviewEra(eraPicker.SelectedItem as string??"7");
        }
        toggle.CheckedChanged+=(_,_)=>UpdatePreview();
        UpdatePreview();
        strength.ValueChanged+=(_,_)=>UpdatePreview(); shine.ValueChanged+=(_,_)=>UpdatePreview(); optics.ValueChanged+=(_,_)=>UpdatePreview();rear.CheckedChanged+=(_,_)=>UpdatePreview();eraPicker.SelectedIndexChanged+=(_,_)=>UpdatePreview();
        tintButton.Click+=(_,_)=>{using var picker=new ColorDialog { Color=tint,FullOpen=true };if(picker.ShowDialog(this)==DialogResult.OK){tint=picker.Color;UpdatePreview();}};
        reset.Click+=(_,_)=>{tint=Color.FromArgb(124,181,222);strength.Value=35;shine.Value=55;optics.Value=55;rear.Checked=false;UpdatePreview();};
        void RefreshAero() { RefreshMainWindowBackdrop(); EraChromeWindow.RefreshSavedChrome(); AppearanceService.Instance.ApplyEffects(); }
        void ObserveHost()
        {
            var host=WindowsAeroEffects.ObserveHost();
            string composition=host.Composition switch{true=>StudioText("on","ενεργό"),false=>StudioText("off","ανενεργό"),_=>StudioText("unknown","άγνωστο")};
            string color=host.Colorization is Color observed?$"#{observed.ToArgb():X8}":StudioText("unknown","άγνωστο");
            string opaque=host.OpaqueBlend switch{true=>StudioText("opaque blend","αδιαφανής σύνθεση"),false=>StudioText("non-opaque blend","μη αδιαφανής σύνθεση"),_=>StudioText("unknown blend","άγνωστη σύνθεση")};
            hostStatus.Text=$"Windows build {host.Build} · DWM {composition}\n"+
                StudioText("System color: ","Χρώμα συστήματος: ")+color+" · "+opaque+"\n"+
                (host.BackdropSupported?StudioText("Documented Acrylic/Mica API supported by build; actual composition still unverified.","Το build υποστηρίζει το τεκμηριωμένο API Acrylic/Mica· η οπτική σύνθεση δεν έχει πιστοποιηθεί."):
                    StudioText("Documented backdrop API unavailable; painted fallback.","Μη διαθέσιμο API backdrop· σχεδιασμένη εναλλακτική."))+
                (!host.Permitted?" · "+StudioText("Suspended by policy","Αναστολή βάσει πολιτικής"):"");
        }
        recheckHost.Click+=(_,_)=>ObserveHost();
        void Status() => status.Text=WindowsAeroEffects.Requested ?
            (WindowsAeroEffects.MaterialPermitted ? StudioText("Requested — actual visibility depends on the window and DWM.","Ενεργό αίτημα — η εμφάνιση εξαρτάται από το παράθυρο και το DWM.") :
             StudioText("Saved; suspended by system policy.","Αποθηκεύτηκε· προσωρινά ανενεργό λόγω ρυθμίσεων συστήματος.")) :
            StudioText("Disabled — selected shell and theme remain unchanged.","Ανενεργό — το επιλεγμένο shell και θέμα παραμένουν αμετάβλητα.");
        toggle.CheckedChanged+=(_,_) =>
        {
            if(updating)return;
            try { StartStudioPreferences.SetWindowsAero(toggle.Checked); RefreshAero(); }
            catch(Exception ex)
            {
                updating=true; toggle.Checked=WindowsAeroEffects.Requested; updating=false;
                MessageBox.Show(this,ex.Message,WindowsAeroEffects.Brand,MessageBoxButtons.OK,MessageBoxIcon.Error);
            }
            Status();
        };
        var appearanceStatus=new Label{AutoSize=true,AccessibleName=StudioText("Appearance save status","Κατάσταση αποθήκευσης εμφάνισης")};
        void MarkUnsaved()=>appearanceStatus.Text=StudioText("Preview changes — apply to save.","Αλλαγές προεπισκόπησης — εφαρμογή για αποθήκευση.");
        strength.ValueChanged+=(_,_)=>MarkUnsaved();shine.ValueChanged+=(_,_)=>MarkUnsaved();
        systemTint.Click+=(_,_)=>{
            var observed=WindowsAeroEffects.ObserveHost().Colorization;
            if(observed is not Color color){appearanceStatus.Text=StudioText("Windows color unavailable.","Το χρώμα Windows δεν είναι διαθέσιμο.");return;}
            tint=Color.FromArgb(color.R,color.G,color.B);UpdatePreview();MarkUnsaved();ObserveHost();
        };
        // These buttons only change preview values until Apply is pressed.
        tintButton.Click+=(_,_)=>{var saved=WindowsAeroEffects.ReadAppearance();if(tint.ToArgb()!=saved.Tint.ToArgb())MarkUnsaved();};
        reset.Click+=(_,_)=>MarkUnsaved();
        save.Click+=(_,_)=>{
            try
            {
                StartStudioPreferences.SetWindowsAeroAppearance(tint.ToArgb()&0xFFFFFF,(int)strength.Value,(int)shine.Value);
                var actual=WindowsAeroEffects.ReadAppearance();
                if(actual.Tint.ToArgb()!=tint.ToArgb()||actual.Strength!=(int)strength.Value||actual.Shine!=(int)shine.Value)
                    throw new InvalidOperationException("Saved Aero appearance could not be verified.");
                RefreshAero();
                appearanceStatus.Text=StudioText("Appearance saved. Native material remains subject to DWM and system policy.","Η εμφάνιση αποθηκεύτηκε. Το εγγενές εφέ υπόκειται στο DWM και στις ρυθμίσεις συστήματος.");
            }
            catch(Exception ex)
            {
                appearanceStatus.Text=StudioText("Appearance application not confirmed.","Η εφαρμογή της εμφάνισης δεν επιβεβαιώθηκε.");
                MessageBox.Show(this,ex.Message,WindowsAeroEffects.Brand);
            }
        };
        card.Controls.Add(toggle); card.Controls.Add(status); card.Controls.Add(preview); card.Controls.Add(controls);
        card.Controls.Add(appearanceStatus);card.Controls.Add(hostStatus);FitAeroPreview();Status();ObserveHost();
        AddText(card,StudioText("Original Vista/7 blur-behind is no longer provided by that API from Windows 8 onward. Native Peek policy and live thumbnails are separate from desktop isolation. No foreign window hiding.",
            "Το αρχικό blur-behind Vista/7 δεν παρέχεται από το ίδιο API από τα Windows 8 και μετά. Η πολιτική Peek και τα ζωντανά thumbnails διαφέρουν από την απομόνωση επιφάνειας εργασίας. Δεν αποκρύπτονται ξένα παράθυρα."));
        AddText(card,StudioText("Tint and reflection adjust the painted OPSIS caption. Optical preview is illustrative only; the live sample requests native DWM Acrylic without desktop capture.",
            "Το χρώμα και η αντανάκλαση αφορούν τη σχεδιασμένη γραμμή τίτλου OPSIS. Η οπτική προεπισκόπηση είναι ενδεικτική· το ζωντανό δείγμα ζητά εγγενές DWM Acrylic χωρίς καταγραφή επιφάνειας εργασίας."));
        var svc=AppearanceService.Instance;
        var explorer=new CheckBox { AutoSize=true,Text=StudioText("Explorer acrylic backdrop (existing window effects)","Φόντο Acrylic στον Explorer (υφιστάμενα εφέ)"),
            Checked=svc.Settings.Effects.ExplorerGlass,Enabled=svc.EngineActive&&WindowsAeroEffects.MaterialPermitted };
        explorer.CheckedChanged+=(_,_)=>{
            if(updating)return;
            bool before=svc.Settings.Effects.ExplorerGlass;
            try { svc.Backup(); svc.Settings.Effects.ExplorerGlass=explorer.Checked; svc.Store.Save(svc.Settings); svc.ApplyEffects(); }
            catch(Exception ex) {
                svc.Settings.Effects.ExplorerGlass=before;
                updating=true;explorer.Checked=before;updating=false;
                MessageBox.Show(this,ex.Message,WindowsAeroEffects.Brand);
            }
        };
        card.Controls.Add(explorer);
        AddText(card,StudioText("Optional native app Acrylic — named executable files only, default backdrop, no competing window effects. Empty list disables it. Windows may reject the effect.",
            "Προαιρετικό Acrylic εγγενών εφαρμογών — μόνο ονομασμένα εκτελέσιμα, προεπιλεγμένο backdrop, χωρίς ανταγωνιστικά εφέ. Κενή λίστα το απενεργοποιεί. Τα Windows ενδέχεται να απορρίψουν το εφέ."));
        var apps=new TextBox{Width=350,PlaceholderText="notepad.exe, app.exe",AccessibleName="Aero native app allowlist"};
        try{apps.Text=string.Join(", ",StartStudioPreferences.Read().WindowsAeroNativeApps);}catch{}
        var appStatus=new Label{AutoSize=true,MaximumSize=new Size(560,0)};
        var appApply=new Button{AutoSize=true,Text=StudioText("Apply app scope","Εφαρμογή εφαρμογών")};
        appApply.Click+=(_,_)=>{
            try
            {
                var names=apps.Text.Split(new[]{',',';',' ','\r','\n'},StringSplitOptions.RemoveEmptyEntries).Select(n=>n.Trim().ToLowerInvariant()).Distinct().ToArray();
                if(names.Length>0&&(!svc.EngineActive||!OpsisModCompatibility.AeroNativeMaterialAllowed()))
                    throw new InvalidOperationException("Native material owner unavailable or competing provider found.");
                StartStudioPreferences.SetAeroNativeApps(names);RefreshAero();
                appStatus.Text=StudioText("Owned Acrylic requests: ","Αιτήματα Acrylic υπό διαχείριση: ")+svc.Effects.AeroOwnedCount;
            }
            catch(Exception ex){appStatus.Text=ex.Message;}
        };
        var appRow=new FlowLayoutPanel{AutoSize=true,WrapContents=true,Width=580};appRow.Controls.Add(apps);appRow.Controls.Add(appApply);
        card.Controls.Add(appRow);card.Controls.Add(appStatus);
        var thumbnailRow=new FlowLayoutPanel { AutoSize=true,WrapContents=true,Width=580 };
        var thumbnailMode=new ComboBox { Width=195,DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName="Aero taskbar thumbnail preference" };
        string[] thumbnailModes={"Follow","Off","Compact","Large"};
        thumbnailMode.Items.AddRange(new object[]{StudioText("Follow taskbar profile","Όπως το Taskbar"),StudioText("Off","Ανενεργές"),StudioText("Compact","Μικρές"),StudioText("Large","Μεγάλες")});
        try { thumbnailMode.SelectedIndex=Array.IndexOf(thumbnailModes,StartStudioPreferences.Read().WindowsAeroThumbnailMode); }
        catch { thumbnailMode.SelectedIndex=0; }
        var thumbApply=new Button { AutoSize=true,Text=StudioText("Apply thumbnails","Εφαρμογή προεπισκοπήσεων") };
        thumbApply.Click+=(_,_)=>{
            if(thumbnailMode.SelectedIndex<0)return;
            try
            {
                StartStudioPreferences.SetAeroThumbnailMode(thumbnailModes[thumbnailMode.SelectedIndex]);
                TaskbarWindowPreview.CloseCurrent();
                // Only refresh an already requested taskbar. Never enable a shell.
                if(AppSettings.Peek().ReplaceWindowsTaskbar)ReplacementTaskbar.RefreshSettings();
            }
            catch(Exception ex){MessageBox.Show(this,ex.Message,WindowsAeroEffects.Brand);}
        };
        thumbnailRow.Controls.Add(new Label{AutoSize=true,Text=StudioText("Live taskbar thumbnails","Ζωντανές προεπισκοπήσεις Taskbar"),Margin=new Padding(0,7,5,0)});
        thumbnailRow.Controls.Add(thumbnailMode);thumbnailRow.Controls.Add(thumbApply);card.Controls.Add(thumbnailRow);
        AddText(card,StudioText("Applies to the OPSIS taskbar on all monitors when it is active; does not enable it or alter native Windows thumbnails. Desktop Peek is separate.",
            "Αφορά τη γραμμή OPSIS σε όλες τις οθόνες όταν είναι ενεργή· δεν την ενεργοποιεί ούτε αλλάζει τις εγγενείς προεπισκοπήσεις Windows. Το Desktop Peek είναι ξεχωριστό."));

        // Current native preferences: not inferred from the OPSIS Shell or skin.
        var native=new FlowLayoutPanel { AutoSize=true,WrapContents=true,Width=580 };
        var snap=new CheckBox { AutoSize=true,Text=StudioText("Aero Snap (Windows)","Aero Snap (Windows)") };
        var animate=new CheckBox { AutoSize=true,Text=StudioText("Minimize / restore animations","Κίνηση ελαχιστοποίησης / επαναφοράς") };
        var applyNative=new Button { AutoSize=true,Text=StudioText("Apply Windows settings","Εφαρμογή ρυθμίσεων Windows") };
        var reloadNative=new Button { AutoSize=true,Text=StudioText("Read current","Ανάγνωση τρεχουσών") };
        var nativeStatus=new Label { AutoSize=true };
        bool oldSnap=false,oldAnimation=false;
        void ReloadNative()
        {
            try
            {
                oldSnap=DesktopEffects.GetWindowArrangement(); oldAnimation=DesktopEffects.GetMinimizeAnimation();
                snap.Checked=oldSnap; animate.Checked=oldAnimation;
                snap.Enabled=animate.Enabled=applyNative.Enabled=true;
                nativeStatus.Text=StudioText("Native settings read.","Αναγνώστηκαν οι εγγενείς ρυθμίσεις.");
            }
            catch(Exception ex)
            {
                snap.Enabled=animate.Enabled=applyNative.Enabled=false;
                nativeStatus.Text=ex.Message;
            }
        }
        applyNative.Click+=(_,_)=>{
            if(MessageBox.Show(this,StudioText("Change these two native Windows preferences?","Να αλλάξουν αυτές οι δύο εγγενείς ρυθμίσεις των Windows;"),
                "Windows Aero",MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            try { DesktopEffects.ApplyAeroNativeOptions(oldSnap,oldAnimation,snap.Checked,animate.Checked); ReloadNative(); }
            catch(Exception ex) { MessageBox.Show(this,ex.Message,WindowsAeroEffects.Brand); ReloadNative(); }
        };
        reloadNative.Click+=(_,_)=>ReloadNative();
        native.Controls.AddRange(new Control[]{snap,animate,applyNative,reloadNative});
        card.Controls.Add(native); card.Controls.Add(nativeStatus); ReloadNative();
        AddAeroShakeAndPeek(card);
        AddButtonGrid(card,(StudioText("Aero Flip 3D","Aero Flip 3D"),(_,_)=>{
            try { if(!DeskFlipEngine.CanOpen()) throw new InvalidOperationException("Window switcher unavailable in this session."); DeskFlipEngine.ShowAeroFlip(); }
            catch(Exception ex) { MessageBox.Show(this,ex.Message,WindowsAeroEffects.Brand); }
        }),(StudioText("Windows Snap & Shake settings","Ρυθμίσεις Snap & Shake των Windows"),(_,_)=>{
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:multitasking"){UseShellExecute=true}); }
            catch(Exception ex) { MessageBox.Show(this,ex.Message,WindowsAeroEffects.Brand); }
        }),(StudioText("Windows visual effects settings","Ρυθμίσεις οπτικών εφέ Windows"),(_,_)=>{
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:easeofaccess-visualeffects"){UseShellExecute=true}); }
            catch(Exception ex) { MessageBox.Show(this,ex.Message,WindowsAeroEffects.Brand); }
        }));
    }

    private void AddOwnWindowPeekPolicy(Control card)
    {
        AddText(card,StudioText("Native Peek policy — OPSIS custom windows only. Windows controls whether Peek is available; these flags do not invoke desktop hover Peek.",
            "Εγγενής πολιτική Peek — μόνο για τα προσαρμοσμένα παράθυρα OPSIS. Τα Windows καθορίζουν τη διαθεσιμότητα του Peek· οι ρυθμίσεις δεν ενεργοποιούν το Desktop Hover Peek."));
        var modes=new[]{"Follow","Allow","Suppress","KeepVisible"};
        var picker=new ComboBox{Width=280,DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName="Native window Peek policy"};
        picker.Items.AddRange(new object[]{StudioText("Windows default","Προεπιλογή Windows"),StudioText("Allow native Peek","Να επιτρέπεται το Peek"),
            StudioText("Suppress own window Peek","Χωρίς προεπισκόπηση δικού μας παραθύρου"),StudioText("Keep own window visible during Peek","Ορατό παράθυρο κατά το Peek")});
        var apply=new Button{AutoSize=true,Text=StudioText("Apply policy","Εφαρμογή πολιτικής")};
        var status=new Label{AutoSize=true,MaximumSize=new Size(560,0)};
        try{picker.SelectedIndex=Array.IndexOf(modes,StartStudioPreferences.Read().WindowsAeroOwnPeekMode);}
        catch(Exception ex){apply.Enabled=picker.Enabled=false;status.Text=ex.Message;}
        apply.Click+=(_,_)=>{
            if(picker.SelectedIndex<0)return;
            try
            {
                StartStudioPreferences.SetAeroOwnPeekMode(modes[picker.SelectedIndex]);
                EraChromeWindow.RefreshSavedChrome();
                var windows=Application.OpenForms.OfType<EraChromeWindow>().Where(f=>f.ChromeInstalled&&f.IsHandleCreated&&!f.IsDisposed).ToArray();
                var failures=windows.Select(f=>f.PeekPolicyFailure).Where(x=>x!=null).Distinct().ToArray();
                status.Text=StudioText("Preference saved. Own windows inspected: ","Η επιλογή αποθηκεύτηκε. Παράθυρα OPSIS που εξετάστηκαν: ")+windows.Length+
                    (windows.Length==0?Environment.NewLine+StudioText("No live custom window to apply this policy to.","Δεν υπάρχει ενεργό προσαρμοσμένο παράθυρο για εφαρμογή."):
                    Environment.NewLine+string.Join("; ",windows.GroupBy(f=>f.PeekPolicyStatus).Select(g=>g.Key+": "+g.Count())))+
                    (failures.Length==0?"":Environment.NewLine+string.Join("; ",failures))+
                    Environment.NewLine+StudioText("DWM flags are set-only; no visual verification or desktop hover Peek.","Οι σημαίες DWM είναι μόνο εγγραφής· δεν πιστοποιείται η εμφάνιση ή το Desktop Hover Peek.");
            }
            catch(Exception ex){status.Text=ex.Message;}
        };
        var row=new FlowLayoutPanel{AutoSize=true,WrapContents=true,Width=580};row.Controls.AddRange(new Control[]{picker,apply});
        card.Controls.Add(row);card.Controls.Add(status);
        AddButtonGrid(card,(StudioText("Windows performance options","Επιλογές επιδόσεων Windows"),(_,_)=>{
            try
            {
                var path=Path.Combine(Environment.SystemDirectory,"SystemPropertiesPerformance.exe");
                if(!File.Exists(path))throw new FileNotFoundException("Windows performance options unavailable.");
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path){UseShellExecute=true})?.Dispose();
            }
            catch(Exception ex){MessageBox.Show(this,ex.Message,WindowsAeroEffects.Brand);}
        }));
    }

    private void AddAeroShakeAndPeek(Control card)
    {
        AddText(card,StudioText("Aero Shake — title bar gesture","Aero Shake — κίνηση γραμμής τίτλου"));
        var row=new FlowLayoutPanel {AutoSize=true,WrapContents=true,Width=580};
        var picker=new ComboBox {Width=220,DropDownStyle=ComboBoxStyle.DropDownList,AccessibleName="Aero Shake preference"};
        picker.Items.AddRange(new object[]{StudioText("Windows default (not set)","Προεπιλογή Windows (χωρίς τιμή)"),StudioText("Enable title bar shake","Ενεργοποίηση Shake"),StudioText("Disable title bar shake","Απενεργοποίηση Shake")});
        var apply=new Button{AutoSize=true,Text=StudioText("Apply Shake","Εφαρμογή Shake")};
        var read=new Button{AutoSize=true,Text=StudioText("Refresh","Ανανέωση")};
        var status=new Label{AutoSize=true,MaximumSize=new Size(560,0)};
        int? observed=null;
        void Reload()
        {
            try
            {
                observed=DesktopEffects.ReadShakePreference();
                picker.SelectedIndex=observed==null?0:observed.Value+1;
                bool managed=DesktopEffects.ShakeManaged();
                picker.Enabled=apply.Enabled=!managed;
                status.Text=managed?StudioText("Managed by policy; no override.","Ελεγχόμενο από πολιτική· δεν επιτρέπεται παράκαμψη."):
                    StudioText("Stored preference; confirm the gesture in Windows. May require sign-out.","Αποθηκευμένη ρύθμιση· επιβεβαιώστε την κίνηση στα Windows. Ενδέχεται να απαιτηθεί αποσύνδεση.");
            }
            catch(Exception ex){picker.Enabled=apply.Enabled=false;status.Text=ex.Message;}
        }
        apply.Click+=(_,_)=>{
            if(picker.SelectedIndex<0)return;
            int? next=picker.SelectedIndex==0?null:picker.SelectedIndex-1;
            if(MessageBox.Show(this,StudioText("Apply this current-user Windows preference?","Εφαρμογή της ρύθμισης Windows για τον τρέχοντα χρήστη;"),WindowsAeroEffects.Brand,
                MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
            try{DesktopEffects.ApplyShakePreference(observed,next);}
            catch(Exception ex){MessageBox.Show(this,ex.Message,WindowsAeroEffects.Brand);}
            Reload();
        };
        read.Click+=(_,_)=>Reload();
        row.Controls.AddRange(new Control[]{picker,apply,read});card.Controls.Add(row);card.Controls.Add(status);Reload();
        var showDesktop=new CheckBox{AutoSize=true,Text=StudioText("Show desktop button on OPSIS taskbar","Κουμπί εμφάνισης επιφάνειας εργασίας στη γραμμή OPSIS")};
        try{showDesktop.Checked=StartStudioPreferences.Read().WindowsAeroDesktopButton;}catch{showDesktop.Enabled=false;}
        bool changing=false;
        showDesktop.CheckedChanged+=(_,_)=>{
            if(changing)return;
            try{StartStudioPreferences.SetAeroDesktopButton(showDesktop.Checked);
                if(AppSettings.Peek().ReplaceWindowsTaskbar)ReplacementTaskbar.RefreshSettings();}
            catch(Exception ex){changing=true;try{showDesktop.Checked=StartStudioPreferences.Read().WindowsAeroDesktopButton;}catch{showDesktop.Enabled=false;}finally{changing=false;}
                MessageBox.Show(this,ex.Message,WindowsAeroEffects.Brand);}
        };
        card.Controls.Add(showDesktop);
        AddOwnWindowPeekPolicy(card);
        AddText(card,StudioText("Desktop Peek — hold Windows + comma to temporarily reveal the desktop; release to restore. OPSIS does not simulate held system keys or hide third-party windows.",
            "Desktop Peek — κρατήστε Windows + κόμμα για προσωρινή εμφάνιση επιφάνειας εργασίας· αφήστε τα πλήκτρα για επιστροφή. Το OPSIS δεν προσομοιώνει παρατεταμένα πλήκτρα ούτε κρύβει παράθυρα τρίτων."));
        AddButtonGrid(card,(StudioText("Show / restore desktop","Εμφάνιση / επαναφορά επιφάνειας εργασίας"),(_,_)=>{
            try{VirtualWorkspaces.ToggleNativeDesktop();}catch(Exception ex){MessageBox.Show(this,ex.Message,WindowsAeroEffects.Brand);}
        }),(StudioText("Native taskbar settings","Εγγενείς ρυθμίσεις γραμμής εργασιών"),(_,_)=>{
            try {System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("ms-settings:taskbar"){UseShellExecute=true});}
            catch(Exception ex){MessageBox.Show(this,ex.Message,WindowsAeroEffects.Brand);}
        }));
    }
}
