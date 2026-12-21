using MotionDesk.Services;

namespace MotionDesk.UI;

/// <summary>Exact normalized parameters and a color swatch; not a GPU/DWM glass preview.</summary>
internal sealed class DesktopMaterialReviewDialog : AppDialog
{
    internal sealed record Difference(string Key,string Before,string After);
    private static string T(string en,string el)=>MainWindow.StudioText(en,el);
    internal static Difference[] Differences(DesktopMaterial current,DesktopMaterial proposed)
    {
        current=current.Normalized();proposed=proposed.Normalized();
        var rows=new List<Difference>();
        void Row(string key,object? before,object? after)
        {
            var a=before?.ToString()??"—";var b=after?.ToString()??"—";
            if(!StringComparer.Ordinal.Equals(a,b))rows.Add(new(key,a,b));
        }
        Row("Mode",current.Mode,proposed.Mode);Row("Tint",current.Tint,proposed.Tint);
        Row("Opacity",current.Opacity,proposed.Opacity);Row("Blur",current.Blur,proposed.Blur);
        Row("Lens",current.Refraction,proposed.Refraction);Row("Rim",current.Rim,proposed.Rim);
        Row("Radius",current.Radius,proposed.Radius);Row("RadiusSet",current.RadiusSet,proposed.RadiusSet);
        Row("Title font",current.TitleFont,proposed.TitleFont);Row("Item font",current.ItemFont,proposed.ItemFont);
        Row("Item font size",current.ItemFontSize,proposed.ItemFontSize);
        Row("Title color",current.TitleColor,proposed.TitleColor);Row("Item color",current.ItemColor,proposed.ItemColor);
        Row("Accent",current.AccentColor,proposed.AccentColor);return rows.ToArray();
    }
    private static string LabelFor(string key)=>key switch
    {
        "Mode"=>T("Mode","Λειτουργία"),"Tint"=>T("Tint","Απόχρωση"),"Opacity"=>T("Opacity %","Αδιαφάνεια %"),
        "Blur"=>T("Blur","Θάμπωμα"),"Lens"=>T("Lens / gloss %","Φακός / γυαλάδα %"),"Rim"=>T("Rim %","Περίγραμμα %"),
        "Radius"=>T("Corner radius","Ακτίνα γωνίας"),"RadiusSet"=>T("Explicit radius","Ρητή ακτίνα"),
        "Title font"=>T("Title font","Γραμματοσειρά τίτλου"),"Item font"=>T("Item font","Γραμματοσειρά στοιχείων"),
        "Item font size"=>T("Item font size","Μέγεθος γραμματοσειράς στοιχείων"),
        "Title color"=>T("Title color","Χρώμα τίτλου"),"Item color"=>T("Item color","Χρώμα στοιχείων"),
        "Accent"=>T("Accent","Χρώμα έμφασης"),_=>key
    };
    internal static Color TintComposite(DesktopMaterial material,Color background)
    {
        material=material.Normalized();var tint=material.Color;int a=material.Opacity;
        int Blend(int src,int dst)=>(src*a+dst*(100-a)+50)/100;
        return Color.FromArgb(Blend(tint.R,background.R),Blend(tint.G,background.G),Blend(tint.B,background.B));
    }
    internal DesktopMaterialReviewDialog(DesktopSurface target,DesktopMaterial current,DesktopMaterial proposed)
    {
        current=current.Normalized();proposed=proposed.Normalized();
        Name="desktop-material-review";Text=T("Review imported material","Έλεγχος εισαγόμενου υλικού");
        ClientSize=new Size(830,555);MinimumSize=new Size(620,450);StartPosition=FormStartPosition.CenterParent;
        AutoScaleMode=AutoScaleMode.Dpi;ShowInTaskbar=false;MinimizeBox=false;MaximizeBox=false;Font=UiTheme.FontBody;
        bool hc=SystemInformation.HighContrast;BackColor=hc?SystemColors.Window:UiTheme.PageBackground;
        ForeColor=hc?SystemColors.WindowText:UiTheme.TextPrimary;
        var body=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=1,RowCount=6,Padding=new Padding(16)};
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        for(int i=0;i<6;i++)body.RowStyles.Add(new RowStyle(i==3?SizeType.Percent:SizeType.AutoSize,i==3?100:0));
        var heading=new Label{AutoSize=true,Font=UiTheme.FontHeading,Text=T("Target: ","Επιφάνεια: ")+target};
        var note=new Label{AutoSize=true,MaximumSize=new Size(770,0),Text=T(
            "Compare normalized imported parameters. Swatches show tint composited over the current app background only; actual blur, DWM and GPU effects follow the existing runtime policy.",
            "Σύγκρινε τις κανονικοποιημένες παραμέτρους. Τα δείγματα δείχνουν μόνο την απόχρωση πάνω στο φόντο της εφαρμογής· τα πραγματικά εφέ DWM/GPU ακολουθούν την υπάρχουσα πολιτική.")};
        var colors=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=1,AutoSize=true};
        colors.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));colors.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,50));
        Control Swatch(string caption,DesktopMaterial material)
        {
            var label=new Label{AutoSize=true,Text=caption+" · "+material.Mode+" · "+material.Tint+" · "+material.Opacity+"%",
                UseMnemonic=false};
            var sample=new Panel{Height=46,Dock=DockStyle.Fill,BackColor=hc?SystemColors.Window:TintComposite(material,UiTheme.PageBackground),
                AccessibleName=caption,AccessibleDescription=label.Text,BorderStyle=BorderStyle.FixedSingle};
            var stack=new TableLayoutPanel{AutoSize=true,Dock=DockStyle.Fill,ColumnCount=1,RowCount=2};
            stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));stack.RowStyles.Add(new RowStyle(SizeType.Absolute,48));
            stack.Controls.Add(label,0,0);stack.Controls.Add(sample,0,1);return stack;
        }
        colors.Controls.Add(Swatch(T("Current","Τρέχον"),current),0,0);
        colors.Controls.Add(Swatch(T("Imported","Εισαγόμενο"),proposed),1,0);
        var table=new ListView{Name="desktop-material-differences",Dock=DockStyle.Fill,View=View.Details,FullRowSelect=true,MultiSelect=false,HideSelection=false,
            BackColor=hc?SystemColors.Window:UiTheme.Surface,ForeColor=ForeColor,AccessibleName=T("Material parameter differences","Διαφορές παραμέτρων υλικού")};
        table.Columns.Add(T("Parameter","Παράμετρος"),245);table.Columns.Add(T("Current","Τρέχον"),225);table.Columns.Add(T("Proposed","Προτεινόμενο"),225);
        var rows=Differences(current,proposed);
        foreach(var row in rows)table.Items.Add(new ListViewItem(new[]{LabelFor(row.Key),row.Before,row.After}));
        var status=new Label{AutoSize=true,MaximumSize=new Size(770,0),Text=T("Changed parameters: ","Αλλαγές παραμέτρων: ")+rows.Length+
            (target==DesktopSurface.Widgets?Environment.NewLine+T("Glass or Solid may also update the existing widget transparency settings.",
            "Glass ή Solid μπορεί να ενημερώσει και τις υπάρχουσες ρυθμίσεις διαφάνειας widgets."):"")};
        var actions=new FlowLayoutPanel{Dock=DockStyle.Fill,AutoSize=true,WrapContents=true,FlowDirection=FlowDirection.RightToLeft};
        var cancel=new Button{Name="desktop-material-cancel",Text=T("Cancel","Ακύρωση"),AutoSize=true,DialogResult=DialogResult.Cancel};
        var apply=new Button{Name="desktop-material-apply",Text=T("Apply material","Εφαρμογή υλικού"),AutoSize=true,DialogResult=DialogResult.OK};
        actions.Controls.AddRange([cancel,apply]);
        body.ClientSizeChanged+=(_,_)=>{int width=Math.Max(180,body.ClientSize.Width-body.Padding.Horizontal);note.MaximumSize=status.MaximumSize=new Size(width,0);};
        body.Controls.Add(heading,0,0);body.Controls.Add(note,0,1);body.Controls.Add(colors,0,2);
        body.Controls.Add(table,0,3);body.Controls.Add(status,0,4);body.Controls.Add(actions,0,5);
        Controls.Add(body);CancelButton=cancel;Shown+=(_,_)=>cancel.Focus();
    }
}
