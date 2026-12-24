using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using MotionDesk.Services;

namespace MotionDesk.UI;

/// <summary>On-demand, OPSIS-owned local file browser with explicit, bounded local operations. No Explorer replacement,
/// shell hooks, background indexing, file association changes or registry writes.
/// The existing ExplorerSessionStore remains the owner of saved folder sessions.</summary>
internal sealed class OpsisFileBrowser : EraChromeWindow
{
    private const int EntryLimit = 2500, HistoryLimit = 64, TabLimit=16;
    private sealed class BrowserTab
    {
        public string[] History=Array.Empty<string>();
        public int Position=-1,Sort,View;
        public Listing? Listing;
        public bool Descending,Hidden;
        public string Filter="";
    }
    private readonly TabControl _tabs=new(){Dock=DockStyle.Fill,Height=35,Multiline=false,ShowToolTips=true,AccessibleName="Explorer tabs / Καρτέλες"};
    private BrowserTab _activeTab=new();
    private bool _tabSync;
    private readonly Button _newTab,_closeTab,_saveTabs;
    private sealed record Entry(string Path, string Name, bool Folder, bool Linked, bool Hidden, long? Bytes, DateTime Modified);
    private sealed record Listing(string Path, Entry[] Rows, bool Truncated);
    private readonly List<string> _history = new();
    private int _position = -1;
    private Listing? _listing;
    private readonly CancellationTokenSource _lifetime = new();
    private CancellationTokenSource? _mutation;
    private readonly Button _cancelMutation=new(){AutoSize=true,Text="Cancel transfer / Ακύρωση",Enabled=false,AccessibleName="Cancel local file operation"};
    private bool _busy, _closed, _descending;
    private int _sort;
    private string _era = "Opsis";
    private readonly TextBox _address = new() { Dock = DockStyle.Fill, AccessibleName = "Folder path / Διαδρομή" };
    private readonly Panel _addressHost=new(){Dock=DockStyle.Fill,MinimumSize=new Size(90,26)};
    private readonly ToolStrip _crumbs=new(){Dock=DockStyle.Fill,GripStyle=ToolStripGripStyle.Hidden,CanOverflow=true,AutoSize=false,AccessibleName="Folder hierarchy / Ιεραρχία φακέλων"};
    private bool _editingAddress=true;
    private readonly TableLayoutPanel _placesHost=new(){Dock=DockStyle.Fill,ColumnCount=1,RowCount=2,Margin=Padding.Empty};
    private readonly FlowLayoutPanel _xpTasks=new(){Dock=DockStyle.Fill,AutoSize=true,FlowDirection=FlowDirection.TopDown,WrapContents=false,Margin=Padding.Empty};
    private readonly List<(Button Shortcut,Button Owner)> _xpTaskLinks=new();
    private readonly TextBox _search = new() { Dock = DockStyle.Fill, PlaceholderText = "Filter this folder / Φίλτρο φακέλου", AccessibleName = "Filter visible files" };
    private readonly EraExplorerListView _list = new() { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true,
        HideSelection = false, MultiSelect = true, ShowItemToolTips = true };
    private readonly EraExplorerListBox _places = new() { Dock = DockStyle.Fill, IntegralHeight = false, AccessibleName = "Places / Τοποθεσίες" };
    private readonly Label _detail = new() { Dock = DockStyle.Fill, AutoEllipsis = true, Padding = new Padding(12) };
    private readonly Label _status = new() { Dock = DockStyle.Bottom, Height = 32, Padding = new Padding(10,6,6,2), AutoEllipsis = true };
    private readonly EraBatchProgress _batchProgress=new(){Dock=DockStyle.Bottom,Height=20,Visible=false};
    private readonly FlowLayoutPanel _toolbar = new() { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
    private readonly TableLayoutPanel _header=new(){Dock=DockStyle.Top,AutoSize=true,ColumnCount=1,Padding=new Padding(10)};
    private readonly TableLayoutPanel _locationRow=new(){Dock=DockStyle.Fill,AutoSize=true,ColumnCount=4};
    private readonly FlowLayoutPanel _navigationRow=new(){AutoSize=true,WrapContents=false,Margin=Padding.Empty,Anchor=AnchorStyles.Left};
    private Control[] _originalToolbarOrder=Array.Empty<Control>();
    private readonly EraExplorerRibbon _ribbon=new();
    private readonly FlowLayoutPanel _modernBar=new(){Dock=DockStyle.Fill,AutoSize=true,WrapContents=true,Margin=Padding.Empty,AccessibleName="Windows 11 command bar"};
    private readonly List<(Button Button,string Role,string Label,Func<bool> Available)> _modernActions=new();
    private readonly ContextMenuStrip _modernMenu=new(){ShowCheckMargin=true,ShowImageMargin=false};
    private readonly ToolTip _modernTips=new();
    private readonly List<Button> _ribbonSelectionCommands=new();
    private readonly List<(Button Quick,Button Owner)> _ribbonQuickCommands=new();
    private readonly Button _savedFolders,_recycleBin;
    private string? _layoutEra;
    private readonly ImageList _icons = new() { ColorDepth = ColorDepth.Depth32Bit };
    private readonly ImageList _smallIcons = new() { ColorDepth = ColorDepth.Depth32Bit };
    private readonly List<(Button Button, string Role)> _artButtons = new();
    private readonly List<Bitmap> _iconArtwork = new();
    private readonly EraListComboBox _profile = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 108, AccessibleName = "Explorer visual profile" };
    private readonly Button _back, _forward, _up, _refresh, _go, _open, _native;
    private readonly EraCommandButton _locationHistory=new(){ToolbarCommand=true,AutoSize=true,Text="▾",AccessibleName="Location history / Ιστορικό διαδρομών",Visible=false};
    private readonly ContextMenuStrip _historyMenu=new(){ShowCheckMargin=true,ShowImageMargin=false};
    private readonly Button _createFolder,_renameItem,_copyItem,_moveItem,_pasteItem;
    private readonly ContextMenuStrip _itemMenu=new();
    private readonly EraCheckBox _hidden = new() { AutoSize = true, Text = "Hidden / Κρυφά" };
    private readonly EraListComboBox _view = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 116, AccessibleName = "File view" };
    private sealed record Place(string Name, string Path,string Role) { public override string ToString() => Name; }

    internal OpsisFileBrowser()
    {
        Text = "OPSIS Explorer";
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(1080, 670); MinimumSize = new Size(680, 440);
        AutoScaleMode = AutoScaleMode.Dpi; Font = UiTheme.FontBody;
        Icon = AppWindowIcon.Value;
        _era = SavedChromeStyle();
        _header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        _newTab=Command("New tab / Νέα καρτέλα","folder",NewTab);
        _closeTab=Command("Close tab / Κλείσιμο καρτέλας","folder",()=>{CloseTab();return Task.CompletedTask;});
        _saveTabs=Command("Save tabs / Αποθήκευση καρτελών","recent",()=>{SaveTabs();return Task.CompletedTask;});
        _tabs.TabPages.Add(new TabPage("Home"){Tag=_activeTab});
        _tabs.SelectedIndexChanged+=(_,_)=>{if(!_tabSync&&!_busy&&_tabs.SelectedTab?.Tag is BrowserTab tab)SwitchTab(tab);};
        _back = Command("Back / Πίσω", "back", async () => await Travel(-1));
        _forward = Command("Forward / Εμπρός", "forward", async () => await Travel(1));
        _locationHistory.Click+=(_,_)=>ShowLocationHistory();
        _up = Command("Up / Πάνω", "up", async () => { if (_listing != null && Directory.GetParent(_listing.Path) is DirectoryInfo parent) await Navigate(parent.FullName); });
        _refresh = Command("Refresh / Ανανέωση", "refresh", async () => { if (_listing != null) await Navigate(_listing.Path, false); });
        _open = Command("Open / Reveal", "folder-open", OpenSelected);
        _native = Command("Windows Explorer", "computer", OpenNative);
        _createFolder=Command("New folder / Νέος φάκελος","new-folder",CreateFolder);
        _renameItem=Command("Rename / Μετονομασία","rename",RenameSelected);
        _copyItem=Command("Copy to… / Αντιγραφή…","copy",()=>TransferSelected(false));
        _pasteItem=Command("Paste / Επικόλληση","paste",PasteClipboard);
        _moveItem=Command("Move to… / Μετακίνηση…","move",()=>TransferSelected(true));
        _cancelMutation.Click+=(_,_)=>{_mutation?.Cancel();_cancelMutation.Enabled=false;_status.Text="Cancelling after current filesystem step / Ακύρωση μετά το τρέχον βήμα…";};
        _toolbar.Controls.Add(_cancelMutation);
        _savedFolders=Command("Saved folders / Συνεδρίες", "recent", ChooseSessionFolder);
        _recycleBin=Command("Recycle Bin / Κάδος ανακύκλωσης","recycle-empty",()=>{
            if(!_busy&&!_closed)
            {
                var info=new ProcessStartInfo("explorer.exe"){UseShellExecute=false};
                info.ArgumentList.Add("shell:RecycleBinFolder");Process.Start(info)?.Dispose();
            }
            return Task.CompletedTask;
        });
        _profile.Items.Add("Follow");
        _profile.Items.AddRange(StartStudioPreferences.CompanionMenuStyles.Cast<object>().ToArray());
        _profile.SelectedItem="Follow";
        _profile.SelectedIndexChanged+=(_,_)=>{
            if(_profile.SelectedItem is string style){_era=style=="Follow"?SavedChromeStyle():style;ApplyAppearance();}
        };
        _view.Items.AddRange(new object[] {"Details","List","Icons"});
        _view.SelectedIndex = 0;
        _view.SelectedIndexChanged += (_,_) => _list.View = _view.SelectedIndex switch {1 => View.List, 2 => View.LargeIcon, _ => View.Details};
        _toolbar.Controls.Add(_profile); _toolbar.Controls.Add(_view); _toolbar.Controls.Add(_hidden);
        _hidden.CheckedChanged += (_,_) => DisplayRows();
        _originalToolbarOrder=_toolbar.Controls.Cast<Control>().ToArray();
        BuildRibbonActions();
        BuildModernActions();
        _locationRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _locationRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,70));
        _locationRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        _locationRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,30));
        _go = new EraCommandButton { ToolbarCommand=true, AutoSize = true, Text = "Go / Μετάβαση", AccessibleName = "Navigate to folder" };
        _go.Click += async (_,_) => await Navigate(_address.Text);
        _address.KeyDown += async (_,e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; await Navigate(_address.Text); } };
        _addressHost.Controls.Add(_crumbs);_addressHost.Controls.Add(_address);
        _crumbs.Visible=false;
        _locationRow.Controls.Add(_addressHost,1,0);_locationRow.Controls.Add(_go,2,0);
        _locationRow.Controls.Add(_navigationRow,0,0);
        _search.TextChanged += (_,_) => DisplayRows();
        var body = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Padding = new Padding(8,0,8,0) };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,155));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,205));
        _placesHost.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));
        _placesHost.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        _placesHost.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        _placesHost.Controls.Add(_xpTasks,0,0);_placesHost.Controls.Add(_places,0,1);
        _xpTasks.Visible=false;
        body.Controls.Add(_placesHost,0,0); body.Controls.Add(_list,1,0); body.Controls.Add(_detail,2,0);
        foreach(var pair in new[]{("New folder / Νέος φάκελος",_createFolder),("Rename / Μετονομασία",_renameItem),("Copy to… / Αντιγραφή…",_copyItem),("Move to… / Μετακίνηση…",_moveItem)})
        {
            var shortcut=new Button{Text=pair.Item1,AutoSize=true,MaximumSize=new Size(145,0),FlatStyle=FlatStyle.Flat,TextAlign=ContentAlignment.MiddleLeft,ForeColor=Color.FromArgb(0,70,213),BackColor=Color.FromArgb(218,231,250)};
            shortcut.FlatAppearance.BorderSize=0;
            shortcut.Click+=(_,_)=>{if(pair.Item2.Enabled)pair.Item2.PerformClick();};
            _xpTaskLinks.Add((shortcut,pair.Item2));
        }
        var taskHeading=new Label{Text="File and Folder Tasks / Εργασίες",AutoSize=true,MaximumSize=new Size(145,0),ForeColor=Color.White,BackColor=Color.FromArgb(58,103,183),Padding=new Padding(4)};
        _xpTasks.Controls.Add(taskHeading);
        foreach(var pair in _xpTaskLinks)_xpTasks.Controls.Add(pair.Shortcut);
        _xpTasks.BackColor=Color.FromArgb(218,231,250);
        body.Resize += (_,_) => { body.ColumnStyles[2].Width = body.ClientSize.Width < 850 ? 0 : 205; };
        _list.Columns.Add("Name / Όνομα",290); _list.Columns.Add("Type / Τύπος",108);
        _list.Columns.Add("Size / Μέγεθος",92); _list.Columns.Add("Modified / Τροποποίηση",148);
        _list.SmallImageList = _smallIcons; _list.LargeImageList = _icons;
        _list.ColumnClick += (_,e) => { _descending = _sort == e.Column && !_descending; _sort = e.Column; DisplayRows(); };
        _list.SelectedIndexChanged += (_,_) => UpdateSelection();
        _list.DoubleClick += async (_,_) => {try{await OpenSelected();}catch(Exception ex){if(!_closed)_status.Text=ex.Message;}};
        _list.KeyDown += async (_,e) =>
        {
            try
            {
                if(e.KeyCode==Keys.Enter){e.SuppressKeyPress=true;await OpenSelected();}
                else if(e.Control&&e.Shift&&e.KeyCode==Keys.C){e.SuppressKeyPress=true;CopySelectedPath();}
                else if(e.Modifiers==Keys.Control&&e.KeyCode==Keys.C){e.SuppressKeyPress=true;CopySelectedToClipboard();}
                else if(e.Modifiers==Keys.Control&&e.KeyCode==Keys.X){e.SuppressKeyPress=true;CopySelectedToClipboard(true);}
                else if(e.Modifiers==Keys.Control&&e.KeyCode==Keys.V){e.SuppressKeyPress=true;await PasteClipboard();}
                else if(e.KeyCode==Keys.F2){e.SuppressKeyPress=true;await RenameSelected();}
                else if(e.KeyCode==Keys.Delete&&!e.Shift){e.SuppressKeyPress=true;await RecycleSelected();}
            }
            catch(Exception ex){if(!_closed)_status.Text=ex.Message;}
        };
        AddItemAction("Open / Άνοιγμα",OpenSelected);
        AddItemAction("Copy to clipboard / Αντιγραφή στο πρόχειρο",()=>{CopySelectedToClipboard();return Task.CompletedTask;});
        AddItemAction("Cut / Αποκοπή",()=>{CopySelectedToClipboard(true);return Task.CompletedTask;});
        AddItemAction("Copy path / Αντιγραφή διαδρομής",()=>{CopySelectedPath();return Task.CompletedTask;});
        AddItemAction("Rename / Μετονομασία",RenameSelected);
        AddItemAction("Copy to folder… / Αντιγραφή σε φάκελο",()=>TransferSelected(false));
        AddItemAction("Move to folder… / Μετακίνηση σε φάκελο",()=>TransferSelected(true));
        AddItemAction("Request Recycle Bin / Μεταφορά στον Κάδο",RecycleSelected);
        AddItemAction("Reveal in Windows Explorer / Εμφάνιση στον Explorer",()=>{RevealSelected();return Task.CompletedTask;});
        AddItemAction("Tags… / Ετικέτες…",()=>{EditTags();return Task.CompletedTask;});
        AddItemAction("Tag collections… / Συλλογές ετικετών…",ShowCollections);
        _itemMenu.Opening+=(_,e)=>e.Cancel=_closed||_busy||Selected is not {Linked:false}; // single-item menu; Ctrl+C supports multiple selections
        _list.MouseDown+=(_,e)=>{
            if(e.Button!=MouseButtons.Right)return;
            var hit=_list.GetItemAt(e.X,e.Y);
            if(hit==null){foreach(ListViewItem item in _list.SelectedItems.Cast<ListViewItem>().ToArray())item.Selected=false;}
            else
            {
                if(!hit.Selected)foreach(ListViewItem item in _list.SelectedItems.Cast<ListViewItem>().ToArray())item.Selected=false;
                hit.Selected=true;hit.Focused=true;
            }
        };
        _list.ContextMenuStrip=_itemMenu;
        AddPlace("Home / Αρχική",Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"folder");
        AddPlace("Desktop / Επιφάνεια",Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),"desktop");
        AddPlace("Documents / Έγγραφα",Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"documents");
        AddPlace("Pictures / Εικόνες",Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),"pictures");
        AddPlace("Music / Μουσική",Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),"music");
        _places.DrawMode=DrawMode.OwnerDrawFixed;
        _places.DrawItem+=(_,e)=>DrawPlace(e);
        _places.DoubleClick += async (_,_) => { if (_places.SelectedItem is Place p) await Navigate(p.Path); };
        _places.KeyDown += async (_,e) => { if (e.KeyCode == Keys.Enter && _places.SelectedItem is Place p) { e.SuppressKeyPress = true; await Navigate(p.Path); } };
        Controls.Add(body); Controls.Add(_batchProgress); Controls.Add(_status); Controls.Add(_header);
        _header.BringToFront(); _batchProgress.BringToFront(); _status.BringToFront();
        KeyPreview = true;
        KeyDown += async (_,e) =>
        {
            if (e.Alt && e.KeyCode == Keys.Left) { e.SuppressKeyPress = true; await Travel(-1); }
            else if (e.Alt && e.KeyCode == Keys.Right) { e.SuppressKeyPress = true; await Travel(1); }
            else if (e.Control && e.KeyCode == Keys.L) { e.SuppressKeyPress = true; EditAddress(); }
            else if(e.Control&&e.KeyCode==Keys.T){e.SuppressKeyPress=true;await NewTab();}
            else if(e.Control&&e.KeyCode==Keys.W){e.SuppressKeyPress=true;CloseTab();}
            else if(e.Control&&e.KeyCode==Keys.Tab&&!_busy){e.SuppressKeyPress=true;_tabs.SelectedIndex=(_tabs.SelectedIndex+(e.Shift?_tabs.TabCount-1:1))%_tabs.TabCount;}
            else if (e.Control && e.KeyCode == Keys.F) { e.SuppressKeyPress = true; _search.Focus(); }
            else if (e.KeyCode == Keys.F5 && _listing != null) { e.SuppressKeyPress = true; await Navigate(_listing.Path,false); }
        };
        ApplyAppearance(); EnableCommands();
        Shown += async (_,_) => await Navigate(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        FormClosed += (_,_) => { _closed = true; _lifetime.Cancel(); };
        Disposed += (_,_) =>
        {
            if (!_closed) { _closed = true; _lifetime.Cancel(); }
            _lifetime.Dispose(); _icons.Dispose();_smallIcons.Dispose();_itemMenu.Dispose();_historyMenu.Dispose();_locationHistory.Dispose();_ribbon.Dispose();_modernMenu.Dispose();_modernTips.Dispose();
            foreach(var item in _modernActions){item.Button.Image?.Dispose();item.Button.Dispose();}
            _modernBar.Dispose();
            foreach (var art in _iconArtwork) art.Dispose();
            foreach (var item in _artButtons) item.Button.Image?.Dispose();
        };
    }

    // Tags are Opsis metadata; the selected file or folder is never modified.
    private void EditTags()
    {
        if(Selected is not {Linked:false} entry)return;
        using var dialog=new Form{Text="Tags / Ετικέτες — "+entry.Name,StartPosition=FormStartPosition.CenterParent,
            ClientSize=new Size(460,110),FormBorderStyle=FormBorderStyle.FixedDialog,MinimizeBox=false,MaximizeBox=false,
            BackColor=UiTheme.Surface,ForeColor=UiTheme.TextPrimary,Font=UiTheme.FontBody};
        var input=new TextBox{Dock=DockStyle.Top,Text=string.Join(", ",ExplorerCollections.TagsFor(entry.Path)),
            AccessibleName="Tags separated by commas / Ετικέτες χωρισμένες με κόμμα",
            PlaceholderText="work, taxes, 2026"};
        var hint=new Label{Dock=DockStyle.Top,Height=26,Text=input.AccessibleName};
        var ok=new Button{Dock=DockStyle.Bottom,Height=35,Text="Save / Αποθήκευση",DialogResult=DialogResult.OK};
        dialog.Controls.Add(input);dialog.Controls.Add(hint);dialog.Controls.Add(ok);dialog.AcceptButton=ok;
        if(dialog.ShowDialog(this)!=DialogResult.OK||_closed)return;
        ExplorerCollections.SetTags(entry.Path,input.Text.Split(','));
        _status.Text="Tags saved; the item was not changed / Οι ετικέτες αποθηκεύτηκαν";
    }
    private async Task ShowCollections()
    {
        using var dialog=new ExplorerCollectionsDialog();
        if(dialog.ShowDialog(this)==DialogResult.OK&&!_closed&&dialog.Folder!=null)await Navigate(dialog.Folder);
    }

    private void AddItemAction(string title,Func<Task> action)
    {
        _itemMenu.Items.Add(title,null,async (_,_)=>{
            if(_busy||_closed)return;
            try{await action();}catch(Exception ex){if(!_closed)_status.Text=ex.Message;}
        });
    }
    private Button Command(string title, string role, Func<Task> action)
    {
        var b = new EraCommandButton { ToolbarCommand=true, Text = title, AutoSize = true, TextImageRelation = TextImageRelation.ImageBeforeText,
            Padding = new Padding(4), AccessibleName = title };
        b.Click += async (_,_) => { try { await action(); } catch (Exception ex) { if (!_closed) _status.Text = ex.Message; } };
        _toolbar.Controls.Add(b); _artButtons.Add((b,role)); return b;
    }
    private void AddPlace(string title, string path,string role)
    {
        if (ExplorerSessionStore.IsLocalFolderSyntax(path)) _places.Items.Add(new Place(title,path,role));
    }
    private void DrawPlace(DrawItemEventArgs e)
    {
        if(e.Index<0||e.Index>=_places.Items.Count)return;
        e.DrawBackground();
        if(_places.Items[e.Index] is not Place place)return;
        var area=e.Bounds;
        int iconIndex=SystemInformation.HighContrast?-1:_smallIcons.Images.IndexOfKey(place.Role);
        if(iconIndex>=0)
        {
            int side=Math.Min(area.Height-2,_smallIcons.ImageSize.Width);
            if(side>0)
            {
                // Draw the existing image-list entry directly; the indexer
                // would allocate a new bitmap on every owner-draw repaint.
                _smallIcons.Draw(e.Graphics,area.X+3,area.Y+(area.Height-side)/2,side,side,iconIndex);
                area.X+=side+8;area.Width-=side+8;
            }
        }
        if(area.Width>0)TextRenderer.DrawText(e.Graphics,place.Name,_places.Font,area,e.ForeColor,TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
        e.DrawFocusRectangle();
    }

    private void EditAddress()
    {
        _editingAddress=true;
        _crumbs.Visible=false;_address.Visible=true;_address.BringToFront();
        _address.Focus();_address.SelectAll();
    }
    private void RefreshBreadcrumbs()
    {
        // Only a successfully opened local folder supplies breadcrumb targets.
        bool historical=EraExplorerBreadcrumbs.Supports(_era)&&_listing!=null;
        if(!historical){_editingAddress=true;_crumbs.Visible=false;_address.Visible=true;return;}
        _crumbs.SuspendLayout();
        try
        {
            foreach(var item in _crumbs.Items.Cast<ToolStripItem>().ToArray()){_crumbs.Items.Remove(item);item.Dispose();}
            var segments=EraExplorerBreadcrumbs.Split(_listing!.Path);
            var menu=new ToolStripDropDownButton("…"){AccessibleName="All parent folders / Όλοι οι γονικοί φάκελοι",DisplayStyle=ToolStripItemDisplayStyle.Text};
            foreach(var segment in segments)
            {
                var item=new ToolStripMenuItem(segment.Label){ToolTipText=segment.Path};
                item.Click+=async (_,_)=>{if(!_closed&&!_busy)await Navigate(segment.Path);};
                menu.DropDownItems.Add(item);
            }
            _crumbs.Items.Add(menu);
            foreach(var segment in segments.TakeLast(4))
            {
                var item=new ToolStripButton(segment.Label){DisplayStyle=ToolStripItemDisplayStyle.Text,ToolTipText=segment.Path,AccessibleName=segment.Path};
                item.Click+=async (_,_)=>{if(!_closed&&!_busy)await Navigate(segment.Path);};
                _crumbs.Items.Add(item);
            }
            var edit=new ToolStripButton("✎"){AccessibleName="Edit folder path / Επεξεργασία διαδρομής",ToolTipText="Edit path (Ctrl+L)",DisplayStyle=ToolStripItemDisplayStyle.Text};
            edit.Click+=(_,_)=>EditAddress();_crumbs.Items.Add(edit);
            _crumbs.Enabled=!_busy;
            _editingAddress=false;_address.Visible=false;_crumbs.Visible=true;_crumbs.BringToFront();
        }
        finally{_crumbs.ResumeLayout(true);}
    }

    private void BuildRibbonActions()
    {
        void Action(string group,string text,Action invoke,bool selection)
        {
            var button=new Button{Text=text,AutoSize=true,AccessibleName=text,FlatStyle=FlatStyle.Flat};
            button.Click+=(_,_)=>{if(_busy||_closed)return;try{invoke();}catch(Exception ex){if(!_closed)_status.Text=ex.Message;}};
            _ribbon.Attach(group,button);
            if(selection)_ribbonSelectionCommands.Add(button);
        }
        Action("Clipboard","Copy / Αντιγραφή",()=>CopySelectedToClipboard(),true);
        Action("Clipboard","Cut / Αποκοπή",()=>CopySelectedToClipboard(true),true);
        Action("Clipboard","Copy path / Διαδρομή",CopySelectedPath,true);
        Action("Select","Select all / Όλα",()=>{foreach(ListViewItem item in _list.Items)item.Selected=true;},false);
        Action("Select","Select none / Κανένα",()=>{foreach(ListViewItem item in _list.Items)item.Selected=false;},false);
        // Direct calls to the existing guarded actions: PerformClick on a
        // hidden Ribbon page would silently fail when the Ribbon is collapsed.
        void Quick(string text,Button owner,Func<Task> run)
        {
            var button=_ribbon.AddQuick(text,async ()=>{
                if(_busy||_closed||!owner.Enabled)return;
                try{await run();}catch(Exception ex){if(!_closed)_status.Text=ex.Message;}
            });
            _ribbonQuickCommands.Add((button,owner));
        }
        Quick("New folder / Νέος",_createFolder,CreateFolder);
        Quick("Refresh / Ανανέωση",_refresh,async ()=>{if(_listing!=null)await Navigate(_listing.Path,false);});
        Quick("Paste / Επικόλληση",_pasteItem,PasteClipboard);
        Quick("Rename / Μετονομασία",_renameItem,RenameSelected);
    }
    internal static string[] ModernCommandRoles()=>new[]{"new-folder","cut","copy","paste","rename","delete","sort","view","more"};

    private void BuildModernActions()
    {
        bool ClipboardSelection()=>_listing!=null&&_list.SelectedItems.Count is >=1 and <=32&&
            _list.SelectedItems.Cast<ListViewItem>().All(item=>item.Tag is Entry {Linked:false});
        void Add(string role,string label,Func<bool> available,Func<Button,Task> run)
        {
            var button=new EraCommandButton{ToolbarCommand=true,AutoSize=true,AccessibleName=label,TextImageRelation=TextImageRelation.ImageBeforeText};
            _modernTips.SetToolTip(button,label);
            button.Click+=async (_,_)=>{if(_busy||_closed||!available())return;try{await run(button);}catch(Exception ex){if(!_closed)_status.Text=ex.Message;}};
            _modernActions.Add((button,role,label,available));
            _modernBar.Controls.Add(button);
        }
        Task Do(Action run){run();return Task.CompletedTask;}
        Add("new-folder","New / Νέο",()=>_createFolder.Enabled,_=>CreateFolder());
        Add("cut","Cut / Αποκοπή",ClipboardSelection,_=>Do(()=>CopySelectedToClipboard(true)));
        Add("copy","Copy / Αντιγραφή",ClipboardSelection,_=>Do(()=>CopySelectedToClipboard()));
        Add("paste","Paste / Επικόλληση",()=>_pasteItem.Enabled,_=>PasteClipboard());
        Add("rename","Rename / Μετονομασία",()=>_renameItem.Enabled,_=>RenameSelected());
        Add("delete","Recycle / Κάδος",()=>_renameItem.Enabled,_=>RecycleSelected());
        Add("sort","Sort / Ταξινόμηση",()=>_listing!=null,b=>Do(()=>ShowModernMenu(b,"sort")));
        Add("view","View / Προβολή",()=>_listing!=null,b=>Do(()=>ShowModernMenu(b,"view")));
        Add("more","More / Περισσότερα",()=>true,b=>Do(()=>ShowModernMenu(b,"more")));
    }
    private bool UsesCompactCommands=>_era is "11" or "Opsis";
    private void ShowModernMenu(Button anchor,string group)
    {
        if(_busy||_closed||!UsesCompactCommands)return;
        string profile=_era;
        _modernMenu.Close();
        while(_modernMenu.Items.Count>0){var old=_modernMenu.Items[0];_modernMenu.Items.RemoveAt(0);old.Dispose();}
        var owner=_activeTab;var listing=_listing;
        void Item(string label,bool enabled,Func<Task> run,bool check=false)
        {
            var item=new ToolStripMenuItem(label){Enabled=enabled,Checked=check};
            item.Click+=async (_,_)=>{
                if(_busy||_closed||_era!=profile||!ReferenceEquals(owner,_activeTab)||!ReferenceEquals(listing,_listing))return;
                try{await run();}catch(Exception ex){if(!_closed)_status.Text=ex.Message;}
            };
            _modernMenu.Items.Add(item);
        }
        Task Do(Action run){run();return Task.CompletedTask;}
        if(group=="sort")
        {
            string[] names={"Name / Όνομα","Type / Τύπος","Size / Μέγεθος","Modified / Τροποποίηση"};
            for(int i=0;i<names.Length;i++){int index=i;Item(names[i],true,()=>Do(()=>{_sort=index;DisplayRows();}),_sort==index);}
            _modernMenu.Items.Add(new ToolStripSeparator());
            Item("Ascending / Αύξουσα",true,()=>Do(()=>{_descending=false;DisplayRows();}),!_descending);
            Item("Descending / Φθίνουσα",true,()=>Do(()=>{_descending=true;DisplayRows();}),_descending);
        }
        else if(group=="view")
        {
            for(int i=0;i<_view.Items.Count;i++){int index=i;Item(_view.Items[i].ToString()??"",true,()=>Do(()=>_view.SelectedIndex=index),_view.SelectedIndex==index);}
            Item("Hidden items / Κρυφά",true,()=>Do(()=>_hidden.Checked=!_hidden.Checked),_hidden.Checked);
        }
        else
        {
            Item("Open / Reveal",_open.Enabled,OpenSelected);
            Item("Windows Explorer",_native.Enabled,OpenNative);
            Item("Copy to… / Αντιγραφή…",_copyItem.Enabled,()=>TransferSelected(false));
            Item("Move to… / Μετακίνηση…",_moveItem.Enabled,()=>TransferSelected(true));
            Item("Copy path / Διαδρομή",_renameItem.Enabled,()=>Do(CopySelectedPath));
            _modernMenu.Items.Add(new ToolStripSeparator());
            Item("New tab / Νέα καρτέλα",_newTab.Enabled,NewTab);
            Item("Close tab / Κλείσιμο καρτέλας",_closeTab.Enabled,()=>Do(CloseTab));
            Item("Save tabs / Αποθήκευση καρτελών",_saveTabs.Enabled,()=>Do(SaveTabs));
            Item("Saved folders / Συνεδρίες",_savedFolders.Enabled,ChooseSessionFolder);
            Item("Tag collections / Συλλογές ετικετών",true,ShowCollections);
            Item("Open Recycle Bin / Κάδος",true,()=>Do(()=>{var info=new ProcessStartInfo("explorer.exe"){UseShellExecute=false};info.ArgumentList.Add("shell:RecycleBinFolder");Process.Start(info)?.Dispose();}));
        }
        _modernMenu.Show(anchor,new Point(0,anchor.Height));
    }
    private void ApplyModernAppearance(bool high)
    {
        bool spectrum=_era=="Opsis";var palette=SpectrumShellStyle.Current;
        _modernBar.AccessibleName=spectrum?"Spectrum commands / Εντολές Spectrum":"Windows 11 command bar";
        _modernBar.BackColor=high?SystemColors.Control:spectrum?palette.Base:Color.FromArgb(249,250,252);
        _modernBar.ForeColor=high?SystemColors.ControlText:spectrum?palette.Ink:Color.FromArgb(32,32,32);
        _modernMenu.Font=EraShellTypography.Body(_era);
        _modernMenu.RenderMode=ToolStripRenderMode.System;
        foreach(var item in _modernActions)
        {
            EraExplorerControls.Apply(item.Button,_era,high);
            if(spectrum&&!high)SpectrumShellStyle.ApplyButton(item.Button,palette,false);
            var old=item.Button.Image;
            bool primary=item.Role is "new-folder" or "sort" or "view" or "more";
            item.Button.Text=high||primary||spectrum?item.Label:"";
            int side=Math.Clamp(20*DeviceDpi/96,16,80);
            item.Button.Image=high?null:spectrum?SpectrumCommandArt.Render(item.Role,side,palette):EraModernCommandArt.Render(item.Role,side);
            item.Button.Margin=spectrum?new Padding(3,3,3,3):new Padding(3);
            item.Button.Padding=spectrum?new Padding(6,2,6,2):Padding.Empty;
            old?.Dispose();
            item.Button.MinimumSize=new Size(Math.Max(36,36*DeviceDpi/96),Math.Max(32,32*DeviceDpi/96));
        }
    }
    private void AttachRibbonCommands()
    {
        _ribbon.Attach("Session",_newTab,_closeTab,_saveTabs,_savedFolders);
        _ribbon.Attach("Open",_native,_open);
        _ribbon.Attach("Clipboard",_pasteItem);
        _ribbon.Attach("Organize",_moveItem,_copyItem,_renameItem);
        _ribbon.Attach("New",_createFolder);
        _ribbon.Attach("Layout",_view);
        _ribbon.Attach("Show/hide",_hidden);
        _ribbon.Attach("File tools",_recycleBin);
        _ribbon.Attach("Utility",_profile,_cancelMutation);
    }

    private void ApplyHeaderLayout()
    {
        if(_layoutEra==_era)return;
        _historyMenu.Close();_modernMenu.Close();
        _locationHistory.Parent?.Controls.Remove(_locationHistory);
        _layoutEra=_era;
        var layout=EraExplorerLayout.For(_era);
        _header.SuspendLayout();_toolbar.SuspendLayout();_locationRow.SuspendLayout();
        try
        {
            // Reparent existing controls rather than duplicate commands or handlers.
            foreach(var control in _originalToolbarOrder)
                _toolbar.Controls.Add(control);
            foreach(var control in _originalToolbarOrder.Reverse())
                _toolbar.Controls.SetChildIndex(control,0);
            if(layout.NavigationAtAddress)
            {
                _navigationRow.Controls.Add(_back);_navigationRow.Controls.Add(_forward);
                if(_era is "Vista" or "7" or "Opsis")_navigationRow.Controls.Add(_locationHistory);
                if(layout.UpAtAddress)_navigationRow.Controls.Add(_up);
                _navigationRow.Controls.Add(_refresh);
            }
            if(_era=="XP")
            {
                _toolbar.Controls.Add(_locationHistory);
                _toolbar.Controls.SetChildIndex(_locationHistory,_toolbar.Controls.GetChildIndex(_forward)+1);
            }
            _locationHistory.Visible=_era is "XP" or "Vista" or "7" or "Opsis";
            bool ribbon=EraExplorerRibbon.Supports(_era);
            if(ribbon)AttachRibbonCommands();
            if(UsesCompactCommands)
            {
                // Keep the existing profile selector and cancellation control accessible.
                _modernBar.Controls.Add(_profile);_modernBar.Controls.Add(_cancelMutation);
            }
            _navigationRow.Visible=layout.NavigationAtAddress;
            _locationRow.Controls.Remove(_search);
            _header.Controls.Clear();_header.RowStyles.Clear();
            _locationRow.ColumnStyles[1].Width=layout.SearchAtAddress?70:100;
            _locationRow.ColumnStyles[3].Width=layout.SearchAtAddress?30:0;
            if(layout.SearchAtAddress)_locationRow.Controls.Add(_search,3,0);
            var rows=layout.Rows;
            _header.RowCount=rows.Length;
            for(int i=0;i<rows.Length;i++)
            {
                Control row=rows[i] switch
                {
                    "commands"=>ribbon?_ribbon:UsesCompactCommands?_modernBar:_toolbar,"address"=>_locationRow,"search"=>_search,"tabs"=>_tabs,
                    _=>throw new InvalidOperationException("Unknown Explorer row")
                };
                _header.RowStyles.Add(rows[i]=="tabs"?new RowStyle(SizeType.Absolute,35):new RowStyle(SizeType.AutoSize));
                _header.Controls.Add(row,0,i);
            }
        }
        finally{_locationRow.ResumeLayout(true);_toolbar.ResumeLayout(true);_header.ResumeLayout(true);}
    }
    private string ArtEra => _era;
    protected override void OnSavedShellVisualsChanged(string era)
    {
        if(_profile.SelectedItem as string!="Follow"||_era==era)return;
        _era=era;ApplyAppearance();
    }
    protected override void OnSystemColorsChanged(EventArgs e)
    {
        base.OnSystemColorsChanged(e);
        if(_profile!=null&&_artButtons!=null&&!IsDisposed&&!Disposing&&IsHandleCreated)ApplyAppearance();
    }
    private void ApplyAppearance()
    {
        bool high = SystemInformation.HighContrast;
        bool opsis = _era=="Opsis";
        var spectrum=SpectrumShellStyle.Current;
        var surface = high ? SystemColors.Window : opsis ? spectrum.Surface : Color.White;
        var ink = high ? SystemColors.WindowText : opsis ? spectrum.Ink : Color.FromArgb(25,34,45);
        var chrome = high ? SystemColors.Control : _era switch
        {
            "XP" => Color.FromArgb(236,233,216), "Vista" => Color.FromArgb(199,219,232),
            "7" => Color.FromArgb(222,239,250), "8" => Color.FromArgb(232,239,245),
            "10" => Color.FromArgb(241,244,248), "11"=>Color.FromArgb(243,246,250), _ => spectrum.Base
        };
        BackColor = chrome; ForeColor = ink; _toolbar.BackColor = chrome; _toolbar.ForeColor = ink;
        _header.BackColor=chrome;_header.ForeColor=ink;_status.BackColor=chrome;_status.ForeColor=ink;
        _placesHost.BackColor=surface;_placesHost.ForeColor=ink;
        foreach (Control field in new Control[]{_list,_places,_search,_address,_detail}) { field.BackColor = surface; field.ForeColor = ink; }
        foreach (var item in _artButtons)
        {
            item.Button.BackColor = surface; item.Button.ForeColor = ink;
            EraExplorerControls.Apply(item.Button,_era,high);
            if(opsis&&!high)SpectrumShellStyle.ApplyButton(item.Button,spectrum,false);
            var old = item.Button.Image;
            item.Button.Image = high ? null : EraShellIconArt.Render(ArtEra,item.Role,Math.Clamp(24*DeviceDpi/96,16,96),24);
            old?.Dispose();
        }
        _icons.Images.Clear();_smallIcons.Images.Clear();
        foreach (var art in _iconArtwork) art.Dispose();
        _iconArtwork.Clear();
        // Render the historically specified logical icon sizes independently.
        // Render physical pixels directly, using separate logical detail levels.
        int smallSide=Math.Clamp(16*DeviceDpi/96,16,64),largeSide=Math.Clamp(32*DeviceDpi/96,32,128);
        _smallIcons.ImageSize=new Size(smallSide,smallSide);
        _icons.ImageSize=new Size(largeSide,largeSide);
        foreach (string role in new[]{"folder","documents","desktop","pictures","music","drive","file","file-image","file-audio","file-video","file-archive","file-app","file-text","file-link"})
        {
            var art = high ? null : EraShellIconArt.Render(ArtEra,role,largeSide,32);
            if (art != null) { _iconArtwork.Add(art); _icons.Images.Add(role,art); }
            var small=high?null:EraShellIconArt.Render(ArtEra,role,smallSide,16);
            if(small!=null)
            {
                _iconArtwork.Add(small);_smallIcons.Images.Add(role,small);
            }
        }
        foreach(var field in new[]{_profile,_view})
        {
            field.FlatStyle=high?FlatStyle.System:_era is "XP" or "Vista" or "7"?FlatStyle.Standard:FlatStyle.Flat;
            field.SetProfile(_era,high);
        }
        _hidden.FlatStyle=high?FlatStyle.System:_era is "XP" or "Vista" or "7"?FlatStyle.Standard:FlatStyle.Flat;
        _hidden.ForeColor=ink;
        _hidden.SetProfile(_era,high);
        _batchProgress.SetProfile(_era,high);
        _itemMenu.Font=EraShellTypography.Body(_era);
        _historyMenu.Font=_itemMenu.Font;
        EraExplorerControls.Apply(_locationHistory,_era,high);
        if(!high&&EraClassicControlArt.Supports(_era))_historyMenu.Renderer=new EraExplorerMenuRenderer(_era);
        else _historyMenu.RenderMode=ToolStripRenderMode.System;
        if(!high&&EraClassicControlArt.Supports(_era))
            _itemMenu.Renderer=new EraExplorerMenuRenderer(_era);
        else _itemMenu.RenderMode=ToolStripRenderMode.System;
        foreach(var button in new[]{_go,_newTab,_closeTab,_saveTabs,_cancelMutation})
        {
            EraExplorerControls.Apply(button,_era,high);
            if(opsis&&!high)SpectrumShellStyle.ApplyButton(button,spectrum,false);
        }
        _list.SetProfile(_era,high);_places.SetProfile(_era,high);
        if(opsis&&!high)SpectrumShellStyle.ApplyButton(_locationHistory,spectrum,false);
        _list.Invalidate();
        _tabs.ForeColor=ink;_tabs.BackColor=chrome;
        SetEraChrome(_era);
        ApplyHeaderLayout();
        _ribbon.SetProfile(_era,high);
        if(UsesCompactCommands)ApplyModernAppearance(high);
        _navigationRow.BackColor=chrome;_navigationRow.ForeColor=ink;
        _xpTasks.Visible=_era=="XP"&&!high;
        _crumbs.Font=EraShellTypography.Body(_era);_crumbs.BackColor=surface;_crumbs.ForeColor=ink;
        if(!high&&EraClassicControlArt.Supports(_era))_crumbs.Renderer=new EraExplorerMenuRenderer(_era);
        else _crumbs.RenderMode=ToolStripRenderMode.System;
        if(!_editingAddress||!_address.Focused)RefreshBreadcrumbs();
        _places.ItemHeight=Math.Max(smallSide+4,_places.Font.Height+4);
        _places.Invalidate();
    }

    private static void RequireLocalFolder(string path)
    {
        if (!ExplorerSessionStore.IsLocalFolderPath(path))
            throw new InvalidOperationException("Choose a local fixed or removable drive folder.");
        MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
        if (!Directory.Exists(path)) throw new DirectoryNotFoundException("Folder not available.");
    }

    private static Listing ReadFolder(string raw, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        RequireLocalFolder(raw);
        string path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(raw));
        var entries = new List<Entry>();
        bool truncated = false;
        foreach (FileSystemInfo item in new DirectoryInfo(path).EnumerateFileSystemInfos())
        {
            token.ThrowIfCancellationRequested();
            if (entries.Count == EntryLimit) { truncated = true; break; }
            var attributes = item.Attributes;
            bool folder = (attributes & FileAttributes.Directory) != 0;
            bool linked = (attributes & FileAttributes.ReparsePoint) != 0;
            long? bytes = !folder && !linked && item is FileInfo f ? f.Length : null;
            entries.Add(new Entry(item.FullName,item.Name,folder,linked,(attributes & FileAttributes.Hidden) != 0,bytes,item.LastWriteTime));
        }
        return new Listing(path,entries.ToArray(),truncated);
    }

    private async Task Navigate(string path, bool record = true, int? newPosition = null)
    {
        if (_closed || _busy) return;
        _historyMenu.Close();_modernMenu.Close();
        _busy = true; EnableCommands(); _status.Text = "Reading folder / Ανάγνωση φακέλου…";
        try
        {
            var token = _lifetime.Token;
            var data = await Task.Run(() => ReadFolder(path,token),token);
            if (_closed || IsDisposed || token.IsCancellationRequested) return;
            bool sameFolder=string.Equals(_listing?.Path,data.Path,StringComparison.OrdinalIgnoreCase);
            _listing = data; _address.Text = data.Path; RefreshBreadcrumbs(); if(!sameFolder)_search.Clear();
            if (record && (_position < 0 || !string.Equals(_history[_position],data.Path,StringComparison.OrdinalIgnoreCase)))
            {
                _history.RemoveRange(_position+1,_history.Count-_position-1);
                _history.Add(data.Path);
                if (_history.Count > HistoryLimit) _history.RemoveAt(0);
                _position = _history.Count-1;
            }
            else if (newPosition.HasValue) _position = newPosition.Value;
            DisplayRows(); CaptureTab(); UpdateTabCaption();
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { if (!_closed) _status.Text = "Folder not opened: " + ex.Message; }
        finally { _busy = false; if (!_closed && !IsDisposed) EnableCommands(); }
    }
    // Bounded per-tab history. Selecting an older entry moves the existing cursor;
    // it does not append another history entry or open an external process.
    internal static int[] HistoryMenuIndices(int count,int position)
        =>count is <1 or >HistoryLimit||position<0||position>=count?Array.Empty<int>():
            Enumerable.Range(Math.Max(0,position-8),Math.Min(count-1,position+8)-Math.Max(0,position-8)+1).Reverse().ToArray();

    private void ClearHistoryMenu()
    {
        while(_historyMenu.Items.Count>0)
        {
            var item=_historyMenu.Items[0];_historyMenu.Items.RemoveAt(0);item.Dispose();
        }
    }
    private void ShowLocationHistory()
    {
        if(_busy||_closed||!_locationHistory.Visible)return;
        // Clear only before reopening, not from Closed: a click can close a menu
        // while its selected item's event is still being dispatched.
        _historyMenu.Close();ClearHistoryMenu();
        var owner=_activeTab;int position=_position;var snapshot=_history.ToArray();
        foreach(int i in HistoryMenuIndices(snapshot.Length,position))
        {
            string path=snapshot[i];
            var item=new ToolStripMenuItem(path.Replace("&","&&")){Checked=i==position,Enabled=i!=position,ToolTipText=path};
            item.Click+=async (_,_)=>
            {
                if(_closed||_busy||!ReferenceEquals(owner,_activeTab)||_position!=position||!_history.SequenceEqual(snapshot,StringComparer.OrdinalIgnoreCase))return;
                await Navigate(path,false,i);
            };
            _historyMenu.Items.Add(item);
        }
        if(_historyMenu.Items.Count>0)_historyMenu.Show(_locationHistory,new Point(0,_locationHistory.Height));
    }
    private Task Travel(int direction)
    {
        int next = _position + direction;
        return next >= 0 && next < _history.Count ? Navigate(_history[next],false,next) : Task.CompletedTask;
    }
    private void DisplayRows()
    {
        if (_listing == null || _closed) return;
        string term = _search.Text.Trim();
        var rows = _listing.Rows.Where(x => term.Length == 0 || x.Name.Contains(term,StringComparison.CurrentCultureIgnoreCase))
            .Where(x => _hidden.Checked || !x.Hidden);
        IOrderedEnumerable<Entry> sorted = rows.OrderByDescending(x => x.Folder);
        sorted = _sort switch
        {
            1 => _descending ? sorted.ThenByDescending(x => TypeLabel(x)) : sorted.ThenBy(x => TypeLabel(x)),
            2 => _descending ? sorted.ThenByDescending(x => x.Bytes) : sorted.ThenBy(x => x.Bytes),
            3 => _descending ? sorted.ThenByDescending(x => x.Modified) : sorted.ThenBy(x => x.Modified),
            _ => _descending ? sorted.ThenByDescending(x => x.Name,StringComparer.CurrentCultureIgnoreCase) :
                sorted.ThenBy(x => x.Name,StringComparer.CurrentCultureIgnoreCase)
        };
        _list.BeginUpdate();
        try
        {
            _list.Items.Clear();
            foreach (var row in sorted)
            {
                var item = new ListViewItem(row.Name) { Tag = row, ImageKey = ItemArt(row), ToolTipText = row.Path };
                item.SubItems.Add(TypeLabel(row)); item.SubItems.Add(row.Bytes is long n ? n.ToString("N0") : "—");
                item.SubItems.Add(row.Modified.ToString("g")); _list.Items.Add(item);
            }
        }
        finally { _list.EndUpdate(); }
        _status.Text = _list.Items.Count + " visible / ορατά" + (_listing.Truncated ? " · limited to first 2500 entries" : "");
        UpdateSelection();
    }
    private static string ItemArt(Entry row)
    {
        if(row.Linked)return "file-link";
        if(row.Folder)return "folder";
        return Path.GetExtension(row.Name).ToLowerInvariant() switch
        {
            ".png" or ".jpg" or ".jpeg" or ".bmp" or ".gif" or ".webp" or ".tiff" or ".svg"=>"file-image",
            ".mp3" or ".wav" or ".flac" or ".aac" or ".ogg" or ".m4a"=>"file-audio",
            ".mp4" or ".mkv" or ".avi" or ".mov" or ".webm" or ".wmv"=>"file-video",
            ".zip" or ".7z" or ".rar" or ".tar" or ".gz"=>"file-archive",
            ".exe" or ".msi" or ".com" or ".bat" or ".cmd"=>"file-app",
            ".txt" or ".md" or ".log" or ".csv" or ".json" or ".xml" or ".ini"=>"file-text",
            _=>"file"
        };
    }
    private static string TypeLabel(Entry e) => e.Linked ? "Link (restricted)" : e.Folder ? "Folder" : Path.GetExtension(e.Name).ToUpperInvariant();
    private Entry? Selected => _list.SelectedItems.Count == 1 ? _list.SelectedItems[0].Tag as Entry : null;
    private void UpdateSelection()
    {
        _detail.Text = Selected is Entry item
            ? item.Name + "\n\n" + TypeLabel(item) + "\n" + (item.Bytes is long n ? n.ToString("N0") + " bytes\n" : "") + item.Modified.ToString("g") + "\n\n" + item.Path
            : _list.SelectedItems.Count>1?_list.SelectedItems.Count+" selected / επιλεγμένα":"Select an item / Επιλέξτε στοιχείο";
        EnableCommands();
    }
    private void EnableCommands()
    {
        _go.Enabled = _places.Enabled = !_busy;
        _back.Enabled = !_busy && _position > 0;
        _forward.Enabled = !_busy && _position >= 0 && _position < _history.Count-1;
        _locationHistory.Enabled=!_busy&&_history.Count>1&&_position>=0;
        _up.Enabled = !_busy && _listing != null && Path.GetPathRoot(_listing.Path) != _listing.Path;
        _refresh.Enabled = _native.Enabled = !_busy && _listing != null;
        _open.Enabled = !_busy && Selected is { Linked: false };
        _createFolder.Enabled=!_busy&&_listing!=null;
        _renameItem.Enabled=_moveItem.Enabled=!_busy&&Selected is {Linked:false};
        _copyItem.Enabled=!_busy&&Selected is {Linked:false};
        _pasteItem.Enabled=!_busy&&_listing!=null;
        _cancelMutation.Enabled=_busy&&_mutation is {IsCancellationRequested:false};
        _tabs.Enabled=!_busy;
        _newTab.Enabled=!_busy&&_tabs.TabCount<TabLimit;
        _closeTab.Enabled=!_busy&&_tabs.TabCount>1;
        _saveTabs.Enabled=!_busy&&(_listing!=null||_tabs.TabPages.Cast<TabPage>().Any(p=>p.Tag is BrowserTab t&&t.Listing!=null));
        _crumbs.Enabled=!_busy;
        foreach(var pair in _xpTaskLinks)pair.Shortcut.Enabled=pair.Owner.Enabled;
        foreach(var button in _ribbonSelectionCommands)button.Enabled=!_busy&&_list.SelectedItems.Count>0;
        _ribbon.SetSelectionAvailable(!_busy&&_list.Items.Count>0);
        foreach(var pair in _ribbonQuickCommands)pair.Quick.Enabled=pair.Owner.Enabled&&!_busy;
        foreach(var item in _modernActions)item.Button.Enabled=!_busy&&!_closed&&item.Available();
    }
    private string? AskName(string title,string initial)
    {
        using var form=new Form{Text=title,StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(430,110),Font=EraShellTypography.Body(_era)};
        var input=new TextBox{Dock=DockStyle.Top,Text=initial,MaxLength=255,AccessibleName="Name / Όνομα"};
        var ok=new EraCommandButton{Dock=DockStyle.Bottom,Text="OK",DialogResult=DialogResult.OK,Height=35};
        EraExplorerControls.Apply(ok,_era,SystemInformation.HighContrast);
        form.Controls.Add(input);form.Controls.Add(ok);form.AcceptButton=ok;
        input.SelectAll();
        return form.ShowDialog(this)==DialogResult.OK?input.Text:null;
    }
    private Task MutateFolder(string folder,Action<CancellationToken> operation)
        =>MutateFolder(folder,(token,_)=>operation(token));
    private async Task MutateFolder(string folder,Action<CancellationToken,IProgress<(int Completed,int Total)>> operation,int batchTotal=0)
    {
        if(_busy||_closed)return;
        using var cancellation=CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _mutation=cancellation;
        _busy=true;EnableCommands();
        _status.Text="Working / Εκτέλεση…";
        if(batchTotal>0)
        {
            _batchProgress.SetCounts(0,batchTotal);
            _batchProgress.Visible=true;
            _status.Text=$"Reviewing {batchTotal} item(s) / Έλεγχος στοιχείων…";
        }
        var progress=new Progress<(int Completed,int Total)>(value=>{
            if(_closed||IsDisposed||!ReferenceEquals(_mutation,cancellation)||batchTotal<=0)return;
            if(value.Total!=batchTotal||value.Completed<0||value.Completed>value.Total)return;
            _batchProgress.SetCounts(value.Completed,value.Total);
            if(!cancellation.IsCancellationRequested)
                _status.Text=$"{value.Completed}/{value.Total} items completed / Ολοκληρωμένα στοιχεία";
        });
        string? error=null;
        try
        {
            var token=cancellation.Token;
            await Task.Run(()=>operation(token,progress),token);
        }
        catch(OperationCanceledException){error="Cancelled / Ακυρώθηκε";}
        catch(Exception ex){error=ex.Message;}
        finally{_mutation=null;_busy=false;if(!_closed&&!IsDisposed){_batchProgress.Visible=false;EnableCommands();}}
        if(_closed||IsDisposed)return;
        await Navigate(folder,false);
        if(error!=null)_status.Text=error;
    }
    private async Task CreateFolder()
    {
        if(_listing is not { } current||_busy)return;
        var name=AskName("New folder / Νέος φάκελος","New folder");
        if(name==null)return;
        await MutateFolder(current.Path,token=>LocalBrowserOperations.CreateFolder(current.Path,name,token));
    }
    private async Task RenameSelected()
    {
        if(_listing is not { } current||Selected is not {Linked:false} row||_busy)return;
        var name=AskName("Rename / Μετονομασία",row.Name);
        if(name==null||name==row.Name)return;
        await MutateFolder(current.Path,token=>LocalBrowserOperations.Rename(current.Path,row.Path,row.Folder,row.Bytes,row.Modified,name,token));
    }
    private async Task TransferSelected(bool move)
    {
        if(_listing is not { } current||Selected is not {Linked:false} row||_busy)return;
        using var picker=new FolderBrowserDialog{Description=move?"Move to folder / Μετακίνηση σε φάκελο":"Copy to folder / Αντιγραφή σε φάκελο",ShowNewFolderButton=false};
        if(picker.ShowDialog(this)!=DialogResult.OK)return;
        string destination=picker.SelectedPath;
        bool crossVolume=move&&!string.Equals(Path.GetPathRoot(row.Path),Path.GetPathRoot(destination),StringComparison.OrdinalIgnoreCase);
        string notice=crossVolume?"Windows handles progress and any collision prompts. Cancel any replacement. / Τα Windows χειρίζονται την πρόοδο και τυχόν συγκρούσεις. Ακυρώστε αντικατάσταση.":"No overwrite / Χωρίς αντικατάσταση.";
        if(MessageBox.Show(this,(move?"Move / Μετακίνηση: ":"Copy / Αντιγραφή: ")+row.Name+"\n→ "+destination+"\n"+notice,
            Text,MessageBoxButtons.YesNo,MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        if(crossVolume)
        {
            await RunNativeFileCommand(current.Path,()=>LocalBrowserOperations.NativeFileOperation(current.Path,row.Path,row.Folder,row.Bytes,row.Modified,destination,Handle,_lifetime.Token));
            return;
        }
        await MutateFolder(current.Path,token=>LocalBrowserOperations.Transfer(current.Path,row.Path,row.Folder,row.Bytes,row.Modified,destination,move,token));
    }
    private async Task RecycleSelected()
    {
        if(_listing is not { } current||ReviewedSelection() is not Entry row)return;
        if(MessageBox.Show(this,"Request Recycle Bin for:\n"+row.Path+(row.Folder?"\nIncluding the folder contents / Μαζί με τα περιεχόμενα":"")+"\nIf Windows offers permanent deletion, cancel it. / Αν τα Windows προτείνουν οριστική διαγραφή, ακυρώστε.",
            Text,MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        await RunNativeFileCommand(current.Path,()=>LocalBrowserOperations.NativeFileOperation(current.Path,row.Path,row.Folder,row.Bytes,row.Modified,null,Handle,_lifetime.Token));
    }
    private async Task RunNativeFileCommand(string folder,Func<Task<bool>> command)
    {
        if(_busy||_closed)return;
        _busy=true;EnableCommands();
        string result;
        try{result=await command()?"Native operation completed; verify in Explorer / Ολοκληρώθηκε η εντολή Windows.":"Cancelled or incomplete / Ακυρώθηκε ή δεν ολοκληρώθηκε.";}
        catch(Exception ex){result=ex.Message;}
        finally{_busy=false;if(!_closed&&!IsDisposed)EnableCommands();}
        if(!_closed&&!IsDisposed){await Navigate(folder,false);_status.Text=result;}
    }
    private Entry? ReviewedSelection()
    {
        if(_busy||_closed||_listing==null||Selected is not {Linked:false} row)return null;
        RequireLocalFolder(_listing.Path);
        MotionDesk.Containers.NativeMigration.RejectReparsePath(row.Path);
        var attrs=File.GetAttributes(row.Path);
        if((attrs&FileAttributes.ReparsePoint)!=0||((attrs&FileAttributes.Directory)!=0)!=row.Folder)
            throw new IOException("Selected item changed; refresh the folder.");
        return row;
    }
    private void CopySelectedPath()
    {
        if(ReviewedSelection() is not Entry row)return;
        Clipboard.SetText(row.Path);
        _status.Text="Path copied / Αντιγράφηκε η διαδρομή";
    }
    private async Task PasteClipboard()
    {
        if(_busy||_closed||_listing is not { } current)return;
        // Read FileDrop and its advisory effect from the same clipboard object.
        // Never interpret an unknown or ambiguous effect as permission to move.
        var data=Clipboard.GetDataObject();
        if(data==null||!data.GetDataPresent(DataFormats.FileDrop,false)||
            data.GetData(DataFormats.FileDrop,false) is not string[] paths)
        {_status.Text="No file or folder in clipboard.";return;}
        if(paths.Length is <1 or >32){_status.Text="Paste supports 1–32 items. Use Windows Explorer for larger batches.";return;}
        if(paths.Any(p=>!ExplorerSessionStore.IsLocalFolderSyntax(p))){_status.Text="Unsupported clipboard path.";return;}
        const string preferred="Preferred DropEffect";
        byte[]? effect=null;
        if(data.GetDataPresent(preferred,false))
        {
            effect=data.GetData(preferred,false) switch
            {
                MemoryStream stream when stream.Length==4=>stream.ToArray(),
                byte[] bytes when bytes.Length==4=>bytes.ToArray(),
                _=>Array.Empty<byte>()
            };
        }
        var intent=ExplorerClipboardPolicy.Parse(effect);
        if(intent==ExplorerClipboardIntent.Unsupported)
        {_status.Text="Ambiguous or unsupported clipboard effect. Copy again or use Windows Explorer.";return;}
        bool move=intent==ExplorerClipboardIntent.Move;
        if(move&&paths.Any(path=>!ExplorerClipboardPolicy.SameVolume(Path.GetPathRoot(path),Path.GetPathRoot(current.Path))))
        {_status.Text="Same-volume cut/paste only. Use Windows Explorer for cross-volume moves.";return;}
        string verb=move?"Move (cut) / Μετακίνηση":"Copy / Αντιγραφή";
        string notice=move?"Same volume only. Source names move only after confirmation; earlier moves remain on failure. Clipboard is not cleared. / Ίδιος τόμος, χωρίς αυτόματη εκκαθάριση προχείρου.":"Earlier copies remain on failure. / Τα προηγούμενα αντίγραφα διατηρούνται.";
        if(MessageBox.Show(this,verb+" "+paths.Length+" item(s)?\n"+string.Join("\n",paths.Take(5))+
            (paths.Length>5?"\n…":"")+"\n→ "+current.Path+"\nNo overwrite / Χωρίς αντικατάσταση.\n"+notice,
            Text,MessageBoxButtons.YesNo,move?MessageBoxIcon.Warning:MessageBoxIcon.Question,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        await MutateFolder(current.Path,(token,progress)=>LocalBrowserOperations.TransferClipboardBatch(paths,current.Path,move,token,progress),paths.Length);
    }
    private void CopySelectedToClipboard(bool move=false)
    {
        if(_busy||_closed||_listing==null||_list.SelectedItems.Count is <1 or >32)return;
        var rows=_list.SelectedItems.Cast<ListViewItem>().Select(x=>x.Tag as Entry).ToArray();
        if(rows.Any(x=>x==null||x.Linked))throw new IOException("Linked or missing selections are not supported.");
        RequireLocalFolder(_listing.Path);
        var paths=new System.Collections.Specialized.StringCollection();
        foreach(var row in rows)
        {
            MotionDesk.Containers.NativeMigration.RejectReparsePath(row!.Path);
            var attrs=File.GetAttributes(row.Path);
            if((attrs&FileAttributes.ReparsePoint)!=0||((attrs&FileAttributes.Directory)!=0)!=row.Folder)
                throw new IOException("Selection changed; refresh the folder.");
            paths.Add(row.Path);
        }
        var data=new DataObject();
        data.SetFileDropList(paths);
        using var effect=new MemoryStream(ExplorerClipboardPolicy.Encode(move),writable:false);
        data.SetData("Preferred DropEffect",false,effect);
        Clipboard.SetDataObject(data,true);
        _status.Text=paths.Count+(move?" marked for cut / επιλέχθηκαν για αποκοπή":" copied for native paste / αντιγράφηκαν στο πρόχειρο");
    }
    private void RevealSelected()
    {
        if(ReviewedSelection() is not Entry row)return;
        var info=new ProcessStartInfo("explorer.exe"){UseShellExecute=false};
        info.ArgumentList.Add("/select,"+row.Path);Process.Start(info)?.Dispose();
    }
    private async Task OpenSelected()
    {
        if(ReviewedSelection() is not Entry row)return;
        if(row.Folder){await Navigate(row.Path);return;}
        RevealSelected(); // native Explorer retains execution and recycling
    }
    private void CaptureTab()
    {
        _activeTab.History=_history.ToArray();_activeTab.Position=_position;_activeTab.Listing=_listing;
        _activeTab.Sort=_sort;_activeTab.Descending=_descending;_activeTab.Hidden=_hidden.Checked;
        _activeTab.View=_view.SelectedIndex;_activeTab.Filter=_search.Text;
    }
    private void UpdateTabCaption()
    {
        var page=_tabs.TabPages.Cast<TabPage>().FirstOrDefault(p=>ReferenceEquals(p.Tag,_activeTab));
        if(page==null)return;
        var path=_activeTab.Listing?.Path;
        string label=path==null?"Home":Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
        page.Text=string.IsNullOrEmpty(label)?path??"Home":label;page.ToolTipText=path??"";
    }
    private void SwitchTab(BrowserTab tab)
    {
        if(ReferenceEquals(tab,_activeTab))return;
        _historyMenu.Close();_modernMenu.Close();
        CaptureTab();_activeTab=tab;
        _listing=null;_history.Clear();_history.AddRange(tab.History);_position=tab.Position;
        _sort=tab.Sort;_descending=tab.Descending;_hidden.Checked=tab.Hidden;_view.SelectedIndex=Math.Clamp(tab.View,0,2);
        _search.Text=tab.Filter;_address.Text=tab.Listing?.Path??"";
        _listing=tab.Listing;RefreshBreadcrumbs();_list.Items.Clear();
        if(_listing!=null)DisplayRows();else{_status.Text="Choose a local folder / Επιλέξτε τοπικό φάκελο";UpdateSelection();}
        EnableCommands();
    }
    private async Task NewTab()
    {
        if(_busy||_closed||_tabs.TabCount>=TabLimit)return;
        string path=Selected is {Folder:true,Linked:false} row?row.Path:_listing?.Path??Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        await AddTab(path);
    }
    private async Task AddTab(string path)
    {
        if(_closed||_busy||_tabs.TabCount>=TabLimit)return;
        var tab=new BrowserTab();var page=new TabPage("Home"){Tag=tab};
        _tabSync=true;
        try{_tabs.TabPages.Add(page);_tabs.SelectedTab=page;}finally{_tabSync=false;}
        SwitchTab(tab);await Navigate(path);
    }
    private void CloseTab()
    {
        if(_busy||_closed||_tabs.TabCount<=1||_tabs.SelectedTab is not TabPage page)return;
        int next=Math.Max(0,_tabs.SelectedIndex-1);
        _tabSync=true;
        try{_tabs.TabPages.Remove(page);page.Dispose();_tabs.SelectedIndex=next;}finally{_tabSync=false;}
        if(_tabs.SelectedTab?.Tag is BrowserTab tab)SwitchTab(tab);
    }
    private void SaveTabs()
    {
        if(_busy||_closed)return;
        CaptureTab();
        var paths=_tabs.TabPages.Cast<TabPage>().Select(p=>(p.Tag as BrowserTab)?.Listing?.Path)
            .OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if(paths.Length==0)return;
        using var form=new Form{Text="Save folder session / Αποθήκευση συνεδρίας",StartPosition=FormStartPosition.CenterParent,ClientSize=new Size(420,130),Font=UiTheme.FontBody};
        var name=new TextBox{Dock=DockStyle.Top,PlaceholderText="New session name / Όνομα",MaxLength=60};
        var label=new Label{Dock=DockStyle.Fill,Text=paths.Length+" distinct local folders; duplicates are saved once."};
        var ok=new Button{Dock=DockStyle.Bottom,Text="Save new session / Αποθήκευση",DialogResult=DialogResult.OK,Height=35};
        form.Controls.Add(label);form.Controls.Add(name);form.Controls.Add(ok);form.AcceptButton=ok;
        if(form.ShowDialog(this)!=DialogResult.OK)return;
        ExplorerSessionStore.SaveNamed(name.Text.Trim(),paths);
        _status.Text="Folder session saved / Αποθηκεύτηκε η συνεδρία";
    }
    private async Task ChooseSessionFolder()
    {
        if (_closed || _busy) return;
        using var picker = new Form { Text = "Saved Explorer folders / Αποθηκευμένοι φάκελοι", StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(640,380), MinimumSize = new Size(440,260), Font = EraShellTypography.Body(_era) };
        var sessions = new EraListComboBox { Dock = DockStyle.Top, DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Saved session" };
        bool high=SystemInformation.HighContrast;
        sessions.SetProfile(_era,high);
        var folders = new ListBox { Dock = DockStyle.Fill, HorizontalScrollbar = true, AccessibleName = "Saved local folders" };
        var go = new EraCommandButton { Dock = DockStyle.Bottom, Text = "Open folder / Άνοιγμα φακέλου", DialogResult = DialogResult.OK, Enabled = false, Height = 36 };
        EraExplorerControls.Apply(go,_era,high);
        var scope=new FlowLayoutPanel{Dock=DockStyle.Bottom,AutoSize=true,WrapContents=true,Padding=new Padding(5)};
        var one=new EraRadioButton{AutoSize=true,Text="Selected folder / Επιλεγμένος φάκελος",Checked=true};
        var all=new EraRadioButton{AutoSize=true,Text="All in tabs / Όλοι σε καρτέλες",Enabled=false};
        foreach(var choice in new[]{one,all}){choice.SetProfile(_era,high);scope.Controls.Add(choice);}
        void SyncScope()
        {
            bool eligible=folders.Items.Count>0&&folders.Items.Count<=TabLimit-_tabs.TabCount;
            all.Enabled=eligible;
            if(!eligible&&all.Checked)one.Checked=true;
            go.Enabled=all.Checked?eligible:folders.SelectedItem is string;
            go.Text=all.Checked?"Open all in tabs / Άνοιγμα όλων":"Open folder / Άνοιγμα φακέλου";
        }
        one.CheckedChanged+=(_,_)=>SyncScope();all.CheckedChanged+=(_,_)=>SyncScope();
        sessions.Items.AddRange(ExplorerSessionStore.ListNamed().Cast<object>().ToArray());
        sessions.SelectedIndexChanged += (_,_) =>
        {
            folders.Items.Clear();
            if (sessions.SelectedItem is string name) folders.Items.AddRange(ExplorerSessionStore.ReadNamed(name).Cast<object>().ToArray());
            if (folders.Items.Count > 0) folders.SelectedIndex = 0;
            SyncScope();
        };
        folders.SelectedIndexChanged += (_,_) => SyncScope();
        folders.DoubleClick += (_,_) => { if (one.Checked&&go.Enabled) picker.DialogResult = DialogResult.OK; };
        picker.Controls.Add(folders); picker.Controls.Add(scope);picker.Controls.Add(go); picker.Controls.Add(sessions);
        picker.AcceptButton = go;
        if (sessions.Items.Count > 0) sessions.SelectedIndex = 0;
        if(picker.ShowDialog(this)!=DialogResult.OK)return;
        if(!all.Checked){if(folders.SelectedItem is string folder)await Navigate(folder);return;}
        var targets=folders.Items.Cast<string>().ToArray();
        if(targets.Length>TabLimit-_tabs.TabCount)return;
        foreach(var path in targets)RequireLocalFolder(path);
        foreach(var path in targets){if(_closed)break;await AddTab(path);}
    }
    private Task OpenNative()
    {
        if (_listing == null || _busy) return Task.CompletedTask;
        RequireLocalFolder(_listing.Path);
        var info = new ProcessStartInfo("explorer.exe") { UseShellExecute = false };
        info.ArgumentList.Add(_listing.Path);
        Process.Start(info)?.Dispose();
        return Task.CompletedTask;
    }
}
