using MotionDesk.Services;
using MotionDesk.Widgets;

namespace MotionDesk.UI;

/// <summary>Presentation only. The existing profile transaction owns all writes.</summary>
internal static class WorkspaceProfileReviewDialog
{
    private sealed record Row(string Category,string Item,string Before,string After);
    private static string T(string en,string el)=>MainWindow.StudioText(en,el);
    private static string BoundsText(Rectangle? bounds)=>bounds is Rectangle r
        ? $"({r.X}, {r.Y}) · {r.Width} × {r.Height}" : T("Not present","Δεν υπάρχει");
    private static string ZoneText(ZoneLayoutData? layout)
    {
        if(layout==null)return T("No explicit layout (default)","Χωρίς ρητή διάταξη (προεπιλογή)");
        var summary=layout.Template+" · "+layout.Zones.Count+" "+T("zones","ζώνες");
        var geometry=layout.Zones.Select((z,i)=>$"{i+1}: {z.X:P1}, {z.Y:P1} · {z.Width:P1} × {z.Height:P1}");
        return summary+Environment.NewLine+string.Join(Environment.NewLine,geometry);
    }
    private static string SettingName(string key)=>key switch
    {
        "GridSnap"=>T("Grid snap","Στοίχιση σε πλέγμα"),
        "SnapThreshold"=>T("Snap threshold","Όριο στοίχισης"),
        "GridSize"=>T("Grid size","Μέγεθος πλέγματος"),
        "VideoPath"=>T("Saved background path","Διαδρομή αποθηκευμένου φόντου"),
        "PerformanceMode"=>T("Performance mode","Λειτουργία απόδοσης"),
        "Enabled"=>T("Background enabled","Ενεργό φόντο"),
        _=>key
    };
    private static string SettingValue(string key,string value)
    {
        if(key is "Enabled" or "GridSnap" && bool.TryParse(value,out var enabled))
            return enabled?T("On","Ενεργό"):T("Off","Ανενεργό");
        if(key is "SnapThreshold" or "GridSize")return value+" px";
        return string.IsNullOrEmpty(value)?T("Not set","Δεν έχει οριστεί"):value;
    }
    private static string FirstLine(string value)=>value.Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries).FirstOrDefault()??"—";

    internal static Form Create(string name,WorkspaceProfileService.ProfileReview review)
    {
        var rows=review.Changes.Select(x=>new Row(T("Widgets","Widgets"),x.Id,BoundsText(x.Before),BoundsText(x.After)))
            .Concat(review.Zones.Select(x=>new Row("DeskZones",x.Device,ZoneText(x.Before),ZoneText(x.After))))
            .Concat(review.Settings.Select(x=>new Row(T("Settings","Ρυθμίσεις"),SettingName(x.Key),
                SettingValue(x.Key,x.Before),SettingValue(x.Key,x.After)))).ToArray();
        bool highContrast=SystemInformation.HighContrast;
        var background=highContrast?SystemColors.Window:UiTheme.PageBackground;
        var surface=highContrast?SystemColors.Window:UiTheme.Surface;
        var foreground=highContrast?SystemColors.WindowText:UiTheme.TextPrimary;
        var dialog=new AppDialog
        {
            Name="workspace-profile-review",Text=T("Review workspace","Έλεγχος χώρου εργασίας"),
            StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(880,560),
            MinimumSize=new Size(640,450),MinimizeBox=false,MaximizeBox=false,ShowInTaskbar=false,
            AutoScaleMode=AutoScaleMode.Dpi,BackColor=background,ForeColor=foreground,Font=UiTheme.FontBody
        };
        var layout=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=1,RowCount=5,Padding=new Padding(16) };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent,56));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent,44));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var heading=new Label { AutoSize=true,Text=T("Workspace: ","Χώρος εργασίας: ")+name,
            Font=UiTheme.FontHeading,ForeColor=foreground,UseMnemonic=false,MaximumSize=new Size(780,0),Margin=new Padding(0,0,0,8) };
        var summary=new Label { Name="workspace-review-summary",AutoSize=true,UseMnemonic=false,ForeColor=foreground,
            MaximumSize=new Size(780,0),Margin=new Padding(0,0,0,12),
            Text=T("Widgets: ","Widgets: ")+review.Changes.Count+"   ·   DeskZones: "+review.Zones.Count+
                T("   ·   Settings: ","   ·   Ρυθμίσεις: ")+review.Settings.Count+Environment.NewLine+
                (rows.Length==0?T("No differences in the reviewed state.","Δεν υπάρχουν διαφορές στην ελεγχόμενη κατάσταση."):
                T("Review the current and proposed values. Select a row for complete details.","Έλεγξε τις τρέχουσες και τις προτεινόμενες τιμές. Επίλεξε γραμμή για πλήρεις λεπτομέρειες."))+
                Environment.NewLine+T("Existing AutoTile policy remains active.","Η υπάρχουσα πολιτική AutoTile παραμένει ενεργή.") };
        var list=new ListView { Name="workspace-review-rows",Dock=DockStyle.Fill,View=System.Windows.Forms.View.Details,
            FullRowSelect=true,MultiSelect=false,HideSelection=false,HeaderStyle=ColumnHeaderStyle.Nonclickable,
            BackColor=surface,ForeColor=foreground,AccessibleName=T("Workspace differences","Διαφορές χώρου εργασίας"),
            Margin=new Padding(0,0,0,8) };
        list.Columns.Add(T("Area","Περιοχή"),110);
        list.Columns.Add(T("Item","Στοιχείο"),200);
        list.Columns.Add(T("Current","Τρέχον"),250);
        list.Columns.Add(T("Proposed","Προτεινόμενο"),250);
        foreach(var row in rows)list.Items.Add(new ListViewItem(new[]{row.Category,row.Item,FirstLine(row.Before),FirstLine(row.After)}));
        var detail=new TextBox { Name="workspace-review-detail",Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,
            ScrollBars=ScrollBars.Both,WordWrap=false,BackColor=surface,ForeColor=foreground,
            AccessibleName=T("Selected difference details","Λεπτομέρειες επιλεγμένης διαφοράς"),Margin=new Padding(0,0,0,8) };
        // Reuse the actual DeskZones preview control. The diagrams are normalized
        // layouts, not monitor screenshots; the complete coordinates remain accessible.
        var detailArea=new TableLayoutPanel { Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,Margin=new Padding(0,0,0,8) };
        detailArea.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        detailArea.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,0));
        detailArea.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        var zonePair=new TableLayoutPanel { Name="workspace-review-zone-pair",Dock=DockStyle.Fill,ColumnCount=2,RowCount=2,
            Visible=false,Margin=new Padding(8,0,0,0) };
        zonePair.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
        zonePair.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
        zonePair.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        zonePair.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        var beforeLabel=new Label { AutoSize=true,Text=T("Current layout","Τρέχουσα διάταξη"),ForeColor=foreground };
        var afterLabel=new Label { AutoSize=true,Text=T("Proposed layout","Προτεινόμενη διάταξη"),ForeColor=foreground };
        var beforePreview=new ZonePreviewPanel { Name="workspace-review-zone-before",Dock=DockStyle.Fill,
            AccessibleName=beforeLabel.Text,TabStop=false };
        var afterPreview=new ZonePreviewPanel { Name="workspace-review-zone-after",Dock=DockStyle.Fill,
            AccessibleName=afterLabel.Text,TabStop=false };
        zonePair.Controls.Add(beforeLabel,0,0);zonePair.Controls.Add(afterLabel,1,0);
        zonePair.Controls.Add(beforePreview,0,1);zonePair.Controls.Add(afterPreview,1,1);
        detailArea.Controls.Add(detail,0,0);detailArea.Controls.Add(zonePair,1,0);
        void SetZonePreview(ZoneLayoutData? before,ZoneLayoutData? after,bool show)
        {
            // In contrast mode, and for absent explicit layouts, the text is
            // authoritative. Never depict an unspecified default as a saved layout.
            show=show && !highContrast;
            zonePair.Visible=show;
            detailArea.ColumnStyles[0].Width=show?54:100;
            detailArea.ColumnStyles[1].Width=show?46:0;
            beforeLabel.Text=before==null?T("Default (not explicit)","Προεπιλογή (μη ρητή)"):T("Current layout","Τρέχουσα διάταξη");
            afterLabel.Text=after==null?T("Default (not explicit)","Προεπιλογή (μη ρητή)"):T("Proposed layout","Προτεινόμενη διάταξη");
            beforePreview.SetLayout(before??new ZoneLayoutData());
            afterPreview.SetLayout(after??new ZoneLayoutData());
            beforePreview.AccessibleDescription=ZoneText(before);
            afterPreview.AccessibleDescription=ZoneText(after);
        }
        void UpdateDetail()
        {
            if(list.SelectedIndices.Count==0){detail.Text="";SetZonePreview(null,null,false);return;}
            int index=list.SelectedIndices[0];
            var row=rows[index];
            detail.Text=row.Category+" · "+row.Item+Environment.NewLine+T("Current:","Τρέχον:")+Environment.NewLine+
                row.Before+Environment.NewLine+T("Proposed:","Προτεινόμενο:")+Environment.NewLine+row.After;
            int zoneIndex=index-review.Changes.Count;
            if(zoneIndex>=0 && zoneIndex<review.Zones.Count)
            {
                var zone=review.Zones[zoneIndex];SetZonePreview(zone.Before,zone.After,true);
            }
            else SetZonePreview(null,null,false);
        }
        list.SelectedIndexChanged+=(_,_)=>UpdateDetail();
        list.ClientSizeChanged+=(_,_)=>{
            int width=Math.Max(520,list.ClientSize.Width-SystemInformation.VerticalScrollBarWidth-4);
            list.Columns[0].Width=Math.Max(85,width*14/100);
            list.Columns[1].Width=Math.Max(115,width*24/100);
            list.Columns[2].Width=Math.Max(150,width*31/100);
            list.Columns[3].Width=Math.Max(150,width-list.Columns[0].Width-list.Columns[1].Width-list.Columns[2].Width);
        };
        layout.ClientSizeChanged+=(_,_)=>{
            int width=Math.Max(180,layout.ClientSize.Width-layout.Padding.Horizontal);
            heading.MaximumSize=new Size(width,0);summary.MaximumSize=new Size(width,0);
        };
        var buttons=new FlowLayoutPanel { Dock=DockStyle.Fill,AutoSize=true,WrapContents=false,FlowDirection=FlowDirection.RightToLeft,
            Margin=new Padding(0),Padding=new Padding(0,6,0,0) };
        var cancel=new Button { Name="workspace-review-cancel",Text=T("Cancel","Ακύρωση"),DialogResult=DialogResult.Cancel,AutoSize=true,MinimumSize=new Size(115,34) };
        var proceed=new Button { Name="workspace-review-continue",Text=T("Continue","Συνέχεια"),DialogResult=DialogResult.OK,AutoSize=true,MinimumSize=new Size(115,34) };
        buttons.Controls.Add(cancel);buttons.Controls.Add(proceed);
        layout.Controls.Add(heading,0,0);layout.Controls.Add(summary,0,1);layout.Controls.Add(list,0,2);
        layout.Controls.Add(detailArea,0,3);layout.Controls.Add(buttons,0,4);
        dialog.Controls.Add(layout);
        dialog.CancelButton=cancel;
        // An accidental Enter on the list must not apply a profile.
        dialog.Shown+=(_,_)=>{if(list.Items.Count>0)list.Items[0].Selected=true;cancel.Focus();};
        return dialog;
    }
}
