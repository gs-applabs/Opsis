using MotionDesk.Services;
using MotionDesk.Widgets;

namespace MotionDesk.UI;

/// <summary>Read-only dashboard projection of the existing monitor, zone, widget and profile owners.</summary>
internal sealed class WorkspaceContextPanel : Panel
{
    internal sealed record MonitorRow(MonitorTopologyService.Display Display,bool ZoneKnown,ZoneLayoutData? ExplicitLayout,int? VisibleWidgets)
    {
        public override string ToString()=>Display.DeviceName+" · "+Display.Bounds.Width+"×"+Display.Bounds.Height+
            " · "+Display.Dpi+" DPI"+(Display.Primary?" · "+T("Primary","Κύρια"):"");
    }
    internal sealed record Snapshot(IReadOnlyList<MonitorRow> Monitors,IReadOnlyList<string>? ProfileNames,DateTimeOffset CapturedAt);
    private static string T(string en,string el)=>MainWindow.StudioText(en,el);

    internal static Snapshot BuildSnapshot(IReadOnlyList<MonitorTopologyService.Display> displays,
        IReadOnlyDictionary<string,ZoneLayoutData?>? explicitZones,IReadOnlyDictionary<string,int>? visibleWidgets,
        IReadOnlyList<string>? profiles,DateTimeOffset capturedAt)
    {
        var rows=displays.OrderByDescending(x=>x.Primary).ThenBy(x=>x.DeviceName,StringComparer.OrdinalIgnoreCase)
            .Select(display=>
            {
                ZoneLayoutData? zone=null;
                bool known=explicitZones!=null&&explicitZones.TryGetValue(display.DeviceName,out zone);
                int? widgets=visibleWidgets==null?null:visibleWidgets.GetValueOrDefault(display.DeviceName);
                return new MonitorRow(display,known,known&&zone!=null?ZoneLayoutStore.CopyLayout(zone):null,widgets);
            }).ToArray();
        // These are saved names, not an assertion that the current desktop matches a profile.
        var names=profiles?.Where(p=>!string.IsNullOrWhiteSpace(p)&&!p.StartsWith("__opsis",StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(p=>p,StringComparer.CurrentCultureIgnoreCase).ToArray();
        return new(rows,names,capturedAt);
    }

    internal static Snapshot ReadSnapshot()
    {
        var displays=MonitorTopologyService.Current();
        IReadOnlyDictionary<string,ZoneLayoutData?>? zones=null;
        IReadOnlyDictionary<string,int>? widgets=null;
        IReadOnlyList<string>? profiles=null;
        try
        {
            // Do not call GetLayout: it may adopt and publish an orphaned layout.
            // Dashboard observation must not change zone storage.
            zones=ZoneLayoutStore.CaptureExplicit(displays.Select(x=>x.DeviceName));
        }
        catch(Exception ex){AttachLog.Write("Dashboard zone snapshot unavailable: "+ex.GetType().Name);}
        try
        {
            widgets=WidgetHostEngine.Instance.GetActiveWidgets().Where(w=>!w.IsDisposed&&w.Visible)
                .GroupBy(w=>Screen.FromControl(w).DeviceName,StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g=>g.Key,g=>g.Count(),StringComparer.OrdinalIgnoreCase);
        }
        catch(Exception ex){AttachLog.Write("Dashboard widget snapshot unavailable: "+ex.GetType().Name);}
        try{profiles=WorkspaceProfileService.ListProfiles();}
        catch(Exception ex){AttachLog.Write("Dashboard profile snapshot unavailable: "+ex.GetType().Name);}
        return BuildSnapshot(displays,zones,widgets,profiles,DateTimeOffset.Now);
    }

    // Do not silently substitute the primary or a same-sized screen after an unplug.
    internal static int RetainMonitor(IReadOnlyList<MonitorRow> rows,MonitorTopologyService.Display? previous,bool initial)
    {
        if(previous==null)return initial&&rows.Count>0?0:-1;
        var matches=rows.Select((row,index)=>(row,index)).Where(x=>
            x.row.Display.Id.Equals(previous.Id,StringComparison.OrdinalIgnoreCase)&&
            x.row.Display.DeviceName.Equals(previous.DeviceName,StringComparison.OrdinalIgnoreCase)).ToArray();
        return matches.Length==1?matches[0].index:-1;
    }

    private readonly Func<Snapshot> _read;
    private readonly ComboBox _monitors=new(){Name="dashboard-context-monitor",Dock=DockStyle.Fill,DropDownStyle=ComboBoxStyle.DropDownList};
    private readonly ComboBox _profiles=new(){Name="dashboard-context-profile",Dock=DockStyle.Fill,DropDownStyle=ComboBoxStyle.DropDownList};
    private readonly TextBox _detail=new(){Name="dashboard-context-details",Dock=DockStyle.Fill,ReadOnly=true,Multiline=true,ScrollBars=ScrollBars.Vertical};
    private readonly ZonePreviewPanel _zones=new(){Name="dashboard-context-zones",Dock=DockStyle.Fill,TabStop=false};
    private readonly Label _summary=new(){Name="dashboard-context-summary",AutoSize=true,UseMnemonic=false};
    private readonly Label _stamp=new(){Name="dashboard-context-stamp",AutoSize=true,UseMnemonic=false};
    private readonly Button _load,_preview;
    private bool _refreshing,_initialized;

    internal WorkspaceContextPanel(Func<Snapshot> read,Action<string> load,Action<string> preview,Action openZones,Action openProfiles)
    {
        _read=read;
        Name="dashboard-workspace-context";Width=700;Height=350;Margin=new Padding(0,0,0,6);
        AccessibleName=T("Workspace context","Κατάσταση χώρου εργασίας");
        Font=UiTheme.FontBody;BackColor=SystemInformation.HighContrast?SystemColors.Window:UiTheme.Surface;
        ForeColor=SystemInformation.HighContrast?SystemColors.WindowText:UiTheme.TextPrimary;
        var body=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=6,Margin=Padding.Empty};
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        body.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        body.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        Control Selector(string title,ComboBox combo)
        {
            combo.AccessibleName=title;
            var row=new TableLayoutPanel{Dock=DockStyle.Fill,AutoSize=true,ColumnCount=2,RowCount=1,Margin=new Padding(0,3,0,4)};
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,128));row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
            row.Controls.Add(new Label{Text=title,AutoSize=true,Margin=new Padding(0,5,5,0)},0,0);row.Controls.Add(combo,1,0);
            return row;
        }
        var detailArea=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=new Padding(0,4,0,4)};
        detailArea.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,62));detailArea.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,38));
        detailArea.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        _detail.BackColor=SystemInformation.HighContrast?SystemColors.Window:UiTheme.PageBackground;
        _detail.ForeColor=ForeColor;_detail.AccessibleName=T("Selected display details","Στοιχεία επιλεγμένης οθόνης");
        _zones.AccessibleName=T("Saved explicit zone layout","Αποθηκευμένη ρητή διάταξη ζωνών");
        detailArea.Controls.Add(_detail,0,0);detailArea.Controls.Add(_zones,1,0);
        if(SystemInformation.HighContrast){_zones.Visible=false;detailArea.ColumnStyles[0].Width=100;detailArea.ColumnStyles[1].Width=0;}
        var buttons=new FlowLayoutPanel{Dock=DockStyle.Fill,AutoSize=true,WrapContents=true,Margin=Padding.Empty};
        Button ActionButton(string id,string label,Action action,int width)
        {
            var button=MainWindow.StudioButton(label,action,width);button.Name=id;buttons.Controls.Add(button);return button;
        }
        _load=ActionButton("dashboard-context-load",T("Review & load","Έλεγχος και φόρτωση"),()=>UseProfile(load),155);
        _preview=ActionButton("dashboard-context-preview",T("Preview 30 s","Προεπισκόπηση 30 δ."),()=>UseProfile(preview),155);
        ActionButton("dashboard-context-edit-zones",T("DeskZones","DeskZones"),openZones,112);
        ActionButton("dashboard-context-manage-profiles",T("Manage profiles","Διαχείριση προφίλ"),openProfiles,145);
        ActionButton("dashboard-context-refresh",T("Refresh snapshot","Ανανέωση στοιχείων"),RefreshSnapshot,155);
        _monitors.SelectedIndexChanged+=(_,_)=>{if(!_refreshing)ShowMonitor();};
        _profiles.SelectedIndexChanged+=(_,_)=>{if(!_refreshing)UpdateProfileActions();};
        body.Controls.Add(_summary,0,0);
        body.Controls.Add(Selector(T("Display","Οθόνη"),_monitors),0,1);
        body.Controls.Add(detailArea,0,2);
        body.Controls.Add(Selector(T("Saved profile","Προφίλ"),_profiles),0,3);
        body.Controls.Add(buttons,0,4);body.Controls.Add(_stamp,0,5);
        Controls.Add(body);
        body.ClientSizeChanged+=(_,_)=>{
            int width=Math.Max(180,body.ClientSize.Width-8);
            if(_summary.MaximumSize.Width!=width)_summary.MaximumSize=new Size(width,0);
            if(_stamp.MaximumSize.Width!=width)_stamp.MaximumSize=new Size(width,0);
        };
        RefreshSnapshot();
    }

    private void UseProfile(Action<string> action)
    {
        if(_profiles.SelectedItem is not string name)return;
        // The actual caller uses the existing reviewed load/rollback path.
        action(name);
        if(!IsDisposed&&!Disposing)RefreshSnapshot();
    }
    private void UpdateProfileActions()
    {
        bool ready=_profiles.SelectedItem is string;
        _load.Enabled=_preview.Enabled=ready;
        _load.AccessibleDescription=_preview.AccessibleDescription=ready?
            T("Uses the existing profile comparison before applying.","Χρησιμοποιεί τον υπάρχοντα έλεγχο προφίλ πριν από την εφαρμογή."):
            T("Select a saved profile first.","Επίλεξε πρώτα αποθηκευμένο προφίλ.");
    }

    internal void RefreshSnapshot()
    {
        if(_refreshing||IsDisposed||Disposing)return;
        _refreshing=true;
        var previous=(_monitors.SelectedItem as MonitorRow)?.Display;
        string? profile=_profiles.SelectedItem as string;
        try
        {
            var snapshot=_read();
            _monitors.BeginUpdate();_profiles.BeginUpdate();
            try
            {
                _monitors.Items.Clear();_monitors.Items.AddRange(snapshot.Monitors.Cast<object>().ToArray());
                _monitors.SelectedIndex=RetainMonitor(snapshot.Monitors,previous,!_initialized);
                _profiles.Items.Clear();
                if(snapshot.ProfileNames!=null)_profiles.Items.AddRange(snapshot.ProfileNames.Cast<object>().ToArray());
                if(profile!=null)
                {
                    int index=Array.FindIndex(_profiles.Items.Cast<string>().ToArray(),p=>p.Equals(profile,StringComparison.OrdinalIgnoreCase));
                    _profiles.SelectedIndex=index;
                }
                else _profiles.SelectedIndex=-1;
            }
            finally{_profiles.EndUpdate();_monitors.EndUpdate();}
            _summary.Text=T("Connected displays: ","Συνδεδεμένες οθόνες: ")+snapshot.Monitors.Count+
                T("   ·   Saved profiles: ","   ·   Αποθηκευμένα προφίλ: ")+(snapshot.ProfileNames?.Count.ToString()??T("Unavailable","Μη διαθέσιμα"));
            _stamp.Text=T("Snapshot: ","Στιγμιότυπο: ")+snapshot.CapturedAt.ToLocalTime().ToString("g")+
                T(" · Refresh after changing the desktop. No profile is assumed active."," · Ανανέωσε μετά από αλλαγές. Δεν θεωρείται ενεργό κάποιο προφίλ.");
            if(previous!=null&&_monitors.SelectedIndex<0)_stamp.Text+=Environment.NewLine+T("Previous display not found; choose a connected display.","Η προηγούμενη οθόνη δεν βρέθηκε· επίλεξε συνδεδεμένη οθόνη.");
        }
        catch(Exception ex)
        {
            _monitors.Items.Clear();_profiles.Items.Clear();
            _summary.Text=T("Workspace snapshot unavailable","Μη διαθέσιμο στιγμιότυπο χώρου εργασίας");
            _stamp.Text=T("Refresh to retry.","Ανανέωσε για νέα προσπάθεια.");
            AttachLog.Write("Workspace context unavailable: "+ex.GetType().Name);
        }
        finally{_initialized=true;_refreshing=false;}
        ShowMonitor();UpdateProfileActions();
    }
    private void ShowMonitor()
    {
        if(_monitors.SelectedItem is not MonitorRow row)
        {
            _detail.Text=T("Select a connected display.","Επίλεξε συνδεδεμένη οθόνη.");
            _zones.SetLayout(new ZoneLayoutData());_zones.AccessibleDescription=_detail.Text;return;
        }
        var d=row.Display;
        string zoneState=!row.ZoneKnown?T("Zone storage unavailable","Μη διαθέσιμη αποθήκευση ζωνών"):
            row.ExplicitLayout==null?T("No explicit saved layout","Χωρίς ρητή αποθηκευμένη διάταξη"):
            row.ExplicitLayout.Template+" · "+row.ExplicitLayout.Zones.Count+" "+T("zones","ζώνες");
        _detail.Text=d.DeviceName+" · "+d.Bounds.Width+" × "+d.Bounds.Height+" · "+d.Dpi+" DPI"+Environment.NewLine+
            T("Work area: ","Περιοχή εργασίας: ")+d.WorkingArea.Width+" × "+d.WorkingArea.Height+" @ "+d.WorkingArea.X+", "+d.WorkingArea.Y+Environment.NewLine+
            T("Visible widget windows: ","Ορατά παράθυρα widgets: ")+(row.VisibleWidgets?.ToString()??T("Unavailable","Μη διαθέσιμα"))+
            Environment.NewLine+T("Saved DeskZones: ","Αποθηκευμένες ζώνες: ")+zoneState;
        if(row.ExplicitLayout is {} layout)
            _detail.Text+=Environment.NewLine+string.Join(Environment.NewLine,layout.Zones.Select((z,i)=>$"{i+1}: {z.X:P0}, {z.Y:P0} · {z.Width:P0} × {z.Height:P0}"));
        _zones.SetLayout(row.ExplicitLayout??new ZoneLayoutData());_zones.AccessibleDescription=zoneState;
    }
}

public sealed partial class MainWindow
{
    private void BuildDashboardWorkspaceContext(Control page)
    {
        var card=AddCardSection(page,StudioText("Workspace context","Κατάσταση χώρου εργασίας"));
        var context=new WorkspaceContextPanel(WorkspaceContextPanel.ReadSnapshot,name=>
        {
            if(ConfirmProfileChanges(name,out var reviewed))
            {
                if(!WorkspaceProfileService.LoadReviewed(name,reviewed))
                    ReportStatus(StudioText("Workspace restore failed.","Αποτυχία επαναφοράς χώρου εργασίας."),StatusKind.Error);
                else ReportStatus(StudioText("Workspace loaded: ","Φορτώθηκε ο χώρος εργασίας: ")+name,StatusKind.Success);
            }
        },PreviewProfileWithRollback,()=>NavigateTo("DeskZones"),()=>NavigateTo("Automation"));
        card.Controls.Add(context);
        void Fit()
        {
            if(context.IsDisposed)return;
            int width=Math.Max(240,card.ClientSize.Width-card.Padding.Horizontal-context.Margin.Horizontal);
            if(context.Width!=width)context.Width=width;
            int height=width<530?410:350;
            if(context.Height!=height)context.Height=height;
        }
        card.ClientSizeChanged+=(_,_)=>Fit();Fit();
    }
}
