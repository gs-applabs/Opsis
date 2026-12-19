using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace MotionDesk.UI;

/// <summary>Reusable, opt-in client caption for OPSIS-owned resizable windows.
/// Never subclasses Explorer or another process. Native system commands,
/// resizing and taskbar identity remain with Windows. High contrast uses the
/// ordinary system frame; the historical drawings are not Microsoft resources.</summary>
public class EraChromeWindow : Form
{
    internal enum CaptionAction { Minimize, Maximize, Close }
    internal sealed record Palette(Color Top, Color Bottom, Color Edge, Color Ink, bool Gloss, bool Round, int Height, int ButtonWidth);
    private string _chromeEra = "Opsis";
    private CaptionSurface? _caption;
    private FlowLayoutPanel? _buttons;
    private CaptionButton? _minimize, _maximize, _close;
    private bool _customFrame;
    private bool _changingFrame;
    private FormWindowState _lastFrameState=FormWindowState.Normal;
    private WindowsAeroEffects.Appearance? _aeroAppearance;
    private bool _aeroFrameExtended;
    private readonly WindowsAeroEffects.OwnPeekPolicy _peekPolicy=new();
    internal string? PeekPolicyFailure=>_peekPolicy.LastFailure;
    internal string PeekPolicyStatus=>_peekPolicy.Status;
    internal bool ChromeInstalled => _caption != null;
    internal static bool IsChromePart(Control c) => c is CaptionSurface or CaptionButton || c.Parent is CaptionSurface;
    private bool _followsSavedChrome;
    private Font? _originalShellFont;
    private void ApplyShellTypography()
    {
        if (_chromeEra=="Opsis")
        {
            if (_originalShellFont!=null) { Font=_originalShellFont; _originalShellFont=null; }
            return;
        }
        _originalShellFont??=Font;
        var font=EraShellTypography.Body(_chromeEra);
        if (!ReferenceEquals(Font,font)) Font=font;
    }
    internal static string SavedChromeStyle()
    {
        try { return Services.StartStudioPreferences.ResolveWindowChrome(Services.StartStudioPreferences.Read()); }
        catch (Exception ex) { Services.RotatingLogger.Write("Window profile: " + ex.Message); return "Opsis"; }
    }
    protected void UseSavedEraChrome()
    {
        _followsSavedChrome = true;
        SetEraChrome(SavedChromeStyle());
    }
    // Derived windows may have companion visual content beyond the caption.
    protected virtual void OnSavedShellVisualsChanged(string era) { }
    internal static void RefreshSavedChrome()
    {
        string era = SavedChromeStyle();
        // Browser instances can retain their explicit per-window selection.
        foreach (var window in Application.OpenForms.OfType<EraChromeWindow>().ToArray())
            if (!window.IsDisposed)
            {
                window.OnSavedShellVisualsChanged(era);
                if (window._followsSavedChrome) window.SetEraChrome(era);
                else if (window.ChromeInstalled) { window.ApplyMaterial(); window.InvalidateCaption(); }
            }
        SecondaryWindowStyler.RefreshWindowFrames();
    }

    internal static bool TryNativePalette(string era, out Color caption, out Color text, out Color border, out int corners)
    {
        var p = ColorsFor(era,true);
        caption=p.Bottom; text=p.Ink; border=p.Edge; corners=CornerPreference(era,false);
        return era is "XP" or "Vista" or "7" or "8" or "10" or "11";
    }

    // DWM only provides supported host corner preferences, not custom
    // XP/Aero frame geometry. Small rounding is a bounded approximation.
    internal static int CornerPreference(string era,bool maximized)
        =>maximized||era is "8" or "10"?1:era is "XP" or "Vista" or "7"?3:2;

    internal static Palette SpectrumCaptionPalette(SpectrumShellStyle.Palette s,bool active)
        => new(active?s.Surface:s.Base,s.Base,active?s.Cyan:s.Edge,s.Ink,false,true,38,44);

    private static Palette ColorsFor(string era, bool active)
    {
        if(era=="Opsis")
        {
            return SpectrumCaptionPalette(SpectrumShellStyle.Current,active);
        }
        Palette p = era switch
        {
            "XP" => new(Color.FromArgb(65,145,250),Color.FromArgb(10,65,191),Color.FromArgb(12,65,174),Color.White,true,true,30,26),
            "Vista" => new(Color.FromArgb(108,150,175),Color.FromArgb(29,53,70),Color.FromArgb(71,108,129),Color.White,true,true,32,31),
            "7" => new(Color.FromArgb(220,241,253),Color.FromArgb(123,173,218),Color.FromArgb(88,136,182),Color.FromArgb(17,34,53),true,true,31,31),
            "8" => new(Color.FromArgb(0,130,154),Color.FromArgb(0,130,154),Color.FromArgb(0,102,126),Color.White,false,false,32,40),
            "10" => new(Color.FromArgb(247,247,247),Color.FromArgb(247,247,247),Color.FromArgb(160,160,160),Color.FromArgb(25,25,25),false,false,32,46),
            "11" => new(UiTheme.Surface,UiTheme.Surface,UiTheme.Border,UiTheme.TextPrimary,false,true,36,46),
            _ => new(UiTheme.SurfaceHover,UiTheme.NavBackground,UiTheme.AccentCyan,UiTheme.TextPrimary,true,true,36,42)
        };
        if (active) return p;
        Color muted = Color.FromArgb((p.Top.R+155)/2,(p.Top.G+155)/2,(p.Top.B+155)/2);
        return p with {Top=muted,Bottom=Color.FromArgb((p.Bottom.R+155)/2,(p.Bottom.G+155)/2,(p.Bottom.B+155)/2),Edge=Color.Gray,
            Ink=muted.GetBrightness()>.53f?Color.FromArgb(30,30,30):Color.White};
    }

    protected void SetEraChrome(string era)
    {
        _chromeEra = era is "XP" or "Vista" or "7" or "8" or "10" or "11" or "Opsis" ? era : "Opsis";
        if (_caption == null)
        {
            _caption = new CaptionSurface(this) { Dock=DockStyle.Top, TabStop=false, AccessibleName="Window title" };
            _buttons = new FlowLayoutPanel { Dock=DockStyle.Right, AutoSize=true, AutoSizeMode=AutoSizeMode.GrowAndShrink,
                WrapContents=false, FlowDirection=FlowDirection.LeftToRight, Margin=Padding.Empty, Padding=Padding.Empty };
            _minimize = new CaptionButton(this,CaptionAction.Minimize,"Minimize / Ελαχιστοποίηση");
            _maximize = new CaptionButton(this,CaptionAction.Maximize,"Maximize / Μεγιστοποίηση");
            _close = new CaptionButton(this,CaptionAction.Close,"Close / Κλείσιμο");
            _buttons.Controls.AddRange(new Control[]{_minimize,_maximize,_close});
            _caption.Controls.Add(_buttons);
            Controls.Add(_caption);
            Activated += (_,_) => {ApplyMaterial();InvalidateCaption();};
            Deactivate += (_,_) => InvalidateCaption();
            TextChanged += (_,_) => InvalidateCaption();
            Resize += (_,_) => {if(_lastFrameState!=WindowState)ApplyMaterial();InvalidateCaption();};
            DpiChanged += (_,_) => {LayoutCaption();ApplyMaterial();};
        }
        ApplyShellTypography();
        ApplyFrameMode();
        LayoutCaption();
    }

    private void ApplyFrameMode()
    {
        if (_caption==null || _changingFrame || IsDisposed) return;
        _changingFrame=true;
        try
        {
            bool custom=!SystemInformation.HighContrast;
            _customFrame=custom;
            var border=custom?FormBorderStyle.None:FormBorderStyle.Sizable;
            if(FormBorderStyle!=border) FormBorderStyle=border;
            _caption.Visible=custom;
            _caption.BringToFront();
            ApplyMaterial();
        }
        finally { _changingFrame=false; }
    }

    protected override CreateParams CreateParams
    {
        get
        {
            var cp=base.CreateParams;
            if(_customFrame)
            {
                // Keep native thick resize frame/system commands and taskbar snap.
                cp.Style|=0x00040000;
                if(ControlBox)cp.Style|=0x00080000;
                else cp.Style&=~0x00080000;
                if(ControlBox&&MinimizeBox)cp.Style|=0x00020000;
                else cp.Style&=~0x00020000;
                if(ControlBox&&MaximizeBox)cp.Style|=0x00010000;
                else cp.Style&=~0x00010000;
            }
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if(ChromeInstalled) ApplyMaterial();
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        _peekPolicy.ForgetHandle();
        _aeroFrameExtended=false;
        base.OnHandleDestroyed(e);
    }

    protected override void OnSystemColorsChanged(EventArgs e)
    {
        base.OnSystemColorsChanged(e);
        ApplyShellTypography(); ApplyFrameMode(); LayoutCaption();
    }

    private int D(int value)=>Math.Max(1,(int)Math.Round(value*DeviceDpi/96.0));
    private bool ActiveCaption=>ContainsFocus||ActiveForm==this;
    private Palette CurrentPalette=>PreviewPalette(_chromeEra,ActiveCaption,_aeroAppearance);
    // Shared presentation contract: the illustration and real custom window
    // use exactly the same era colours, tint and geometry.
    internal static Palette PreviewPalette(string era,bool active,WindowsAeroEffects.Appearance? appearance)
    {
        if(SystemInformation.HighContrast)return new(SystemColors.Control,SystemColors.Control,SystemColors.WindowText,SystemColors.ControlText,false,false,32,42);
        var p=ColorsFor(era,active);
        if(appearance is not { } a)return p;
        int strength=active?a.Strength:a.Strength/2;
        var top=WindowsAeroEffects.Blend(p.Top,a.Tint,strength/2);
        var bottom=WindowsAeroEffects.Blend(p.Bottom,a.Tint,strength);
        var ink=Services.TextContrast.Readable(p.Ink,bottom);
        return p with {Top=top,Bottom=bottom,Ink=ink,Edge=WindowsAeroEffects.Blend(p.Edge,a.Tint,strength),Gloss=true};
    }
    private void LayoutCaption()
    {
        if(_caption==null||_buttons==null||_minimize==null||_maximize==null||_close==null) return;
        var p=CurrentPalette;
        _caption.Height=D(p.Height);
        foreach(var b in new[]{_minimize,_maximize,_close})
        {
            var action=b==_close?CaptionAction.Close:b==_maximize?CaptionAction.Maximize:CaptionAction.Minimize;
            var metrics=CaptionMetricsFor(_chromeEra,action);
            b.Size=new Size(D(metrics.Width),D(metrics.Height));
            b.Margin=new Padding(metrics.Gap==0?0:D(metrics.Gap),metrics.Top==0?0:D(metrics.Top),0,0);
        }
        _minimize.Visible=ControlBox&&MinimizeBox;
        _maximize.Visible=ControlBox&&MaximizeBox;
        _close.Visible=ControlBox;
        _buttons.BackColor=p.Bottom;
        InvalidateCaption();
    }

    private void InvalidateCaption()
    {
        if(_caption==null || _caption.IsDisposed) return;
        if(_maximize!=null)
        {
            _maximize.AccessibleName=WindowState==FormWindowState.Maximized?"Restore / Επαναφορά":"Maximize / Μεγιστοποίηση";
            _maximize.AccessibleDescription=_maximize.AccessibleName;
            _maximize.Invalidate();
        }
        if(_buttons!=null)
        {
            _buttons.BackColor=CurrentPalette.Bottom;
            _buttons.Invalidate(true);
        }
        _caption.Invalidate();
    }

    private void ApplyMaterial()
    {
        if(!IsHandleCreated || IsDisposed) return;
        _peekPolicy.Refresh(this,_customFrame);
        bool glass=_customFrame && WindowsAeroEffects.Effective;
        _aeroAppearance=glass?WindowsAeroEffects.ReadAppearance():null;
        bool mica=_customFrame && _chromeEra=="11" && WindowsAeroEffects.MaterialPermitted;
        // Request the actual supported DWM backdrop; the authored caption has
        // a deterministic painted fallback even if the request is unsupported
        // or the WinForms client remains opaque. No whole-window opacity.
        // A shared native request verifies the actual backdrop attribute;
        // the deterministic caption remains available when this fails.
        _aeroFrameExtended=glass&&WindowsAeroEffects.RequestOwnFrame(Handle,3,D(CurrentPalette.Height)).Accepted;
        if(!glass)
        {
            WindowsAeroEffects.TryExtendFrame(Handle,0);
            GlassBlur.TryApplySystemBackdrop(Handle,mica?2:1);
        }
        _lastFrameState=WindowState;
        int corner=_customFrame?CornerPreference(_chromeEra,WindowState==FormWindowState.Maximized):0;
        var c=CurrentPalette.Edge;
        int border=_customFrame?(c.R|(c.G<<8)|(c.B<<16)):unchecked((int)0xffffffff);
        try
        {
            DwmSetWindowAttribute(Handle,33,ref corner,4);
            DwmSetWindowAttribute(Handle,34,ref border,4);
        }
        catch(DllNotFoundException){} catch(EntryPointNotFoundException){}
    }

    private void ExecuteCaption(CaptionAction action)
    {
        if(IsDisposed||!IsHandleCreated) return;
        int cmd=action switch
        {
            CaptionAction.Minimize when ControlBox&&MinimizeBox=>0xF020,
            CaptionAction.Maximize when ControlBox&&MaximizeBox=>WindowState==FormWindowState.Maximized?0xF120:0xF030,
            CaptionAction.Close when ControlBox=>0xF060,
            _=>0
        };
        if(cmd!=0)SendMessage(Handle,0x0112,new IntPtr(cmd),IntPtr.Zero);
    }

    private void ShowSystemMenu(Point screen)
    {
        if(!IsHandleCreated||!ControlBox)return;
        IntPtr menu=GetSystemMenu(Handle,false);
        if(menu==IntPtr.Zero)return;
        uint cmd=TrackPopupMenuEx(menu,0x0100|0x0002,screen.X,screen.Y,Handle,IntPtr.Zero);
        if(cmd!=0)SendMessage(Handle,0x0112,new IntPtr((long)cmd),IntPtr.Zero);
    }

    protected override void WndProc(ref Message m)
    {
        base.WndProc(ref m);
        if(m.Msg==0x031E&&ChromeInstalled&&!IsDisposed&&!Disposing)
        {ApplyMaterial();InvalidateCaption();}
        if (!_customFrame || _caption==null || m.Msg!=0x0084 || m.Result.ToInt32()!=1) return;
        long raw=m.LParam.ToInt64();
        var pt=PointToClient(new Point(unchecked((short)(raw&0xffff)),unchecked((short)((raw>>16)&0xffff))));
        if(WindowState==FormWindowState.Normal)
        {
            int edge=D(6);bool left=pt.X<edge,right=pt.X>=ClientSize.Width-edge,top=pt.Y<edge,bottom=pt.Y>=ClientSize.Height-edge;
            int hit=top?(left?13:right?14:12):bottom?(left?16:right?17:15):left?10:right?11:0;
            if(hit!=0){m.Result=new IntPtr(hit);return;}
        }
        if(_caption.Bounds.Contains(pt) && (_buttons==null || !_buttons.Bounds.Contains(new Point(pt.X-_caption.Left,pt.Y-_caption.Top))))
            m.Result=new IntPtr(2); // HTCAPTION: native drag, double-click, right-click.
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if(_customFrame && ControlBox && keyData==(Keys.Alt|Keys.Space) && _caption!=null)
        { ShowSystemMenu(_caption.PointToScreen(new Point(0,_caption.Height)));return true; }
        return base.ProcessCmdKey(ref msg,keyData);
    }

    private sealed class CaptionSurface : Panel
    {
        private readonly EraChromeWindow _owner;
        internal CaptionSurface(EraChromeWindow owner)
        {
            _owner=owner;
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer|ControlStyles.ResizeRedraw,true);
        }
        protected override void WndProc(ref Message m)
        {
            // Let the owning form provide native hit-testing for the caption,
            // while the actual child buttons retain their own input.
            if(m.Msg==0x0084){m.Result=new IntPtr(-1);return;}
            base.WndProc(ref m);
        }
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var r=ClientRectangle;if(r.Width<1||r.Height<1)return;
            var p=_owner.CurrentPalette;
            using var fill=new LinearGradientBrush(r,p.Top,p.Bottom,90f);
            e.Graphics.FillRectangle(fill,r);
            if(p.Gloss)
            {
                AeroReflectionArt.Draw(e.Graphics,r,_owner._chromeEra,_owner._aeroAppearance?.Shine??55,
                    _owner.ActiveCaption,_owner._aeroAppearance!=null,SystemInformation.HighContrast);
            }
            using var edge=new Pen(p.Edge);
            e.Graphics.DrawLine(edge,0,r.Height-1,r.Width,r.Height-1);
            if(_owner._aeroFrameExtended&&!SystemInformation.HighContrast)
            {
                using var material=new SolidBrush(Color.Black);
                e.Graphics.FillRectangle(material,0,0,r.Width,Math.Min(_owner.D(3),r.Height));
            }
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var p=_owner.CurrentPalette;
            // Historical small icons use a 16-DIP footprint; Spectrum keeps
            // its larger authored mark. Preserve clipping at extreme DPI.
            int size=Math.Max(1,Math.Min(Height-2,_owner.D(_owner._chromeEra=="Opsis"?24:16)));
            int margin=_owner.D(5);
            var mark=new Rectangle(margin,(Height-size)/2,size,size);
            if(_owner._chromeEra == "Opsis")
                OpsisStartButtonArt.Draw(e.Graphics,mark,OpsisStartButtonArt.DefaultStyle);
            else if(_owner.Icon!=null)e.Graphics.DrawIcon(_owner.Icon,mark);
            int right=_owner._buttons?.Left??Width;
            var text=new Rectangle(mark.Right+_owner.D(6),0,Math.Max(1,right-mark.Right-_owner.D(10)),Height);
            using var font=EraShellTypography.Create(_owner._chromeEra,
                _owner._chromeEra=="XP"?8f:9f,
                _owner._chromeEra=="XP"?FontStyle.Bold:FontStyle.Regular);
            TextRenderer.DrawText(e.Graphics,_owner.Text,font,text,p.Ink,TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix);
        }
    }

    private sealed class CaptionButton : Button
    {
        private readonly EraChromeWindow _owner;
        private readonly CaptionAction _action;
        private bool _hover,_pressed;
        internal CaptionButton(EraChromeWindow owner,CaptionAction action,string name)
        {
            _owner=owner;_action=action;AccessibleName=name;Text="";
            FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;UseVisualStyleBackColor=false;
            SetStyle(ControlStyles.UserPaint|ControlStyles.AllPaintingInWmPaint|ControlStyles.OptimizedDoubleBuffer,true);
            Click+=(_,_)=>_owner.ExecuteCaption(_action);
        }
        protected override void OnMouseEnter(EventArgs e){base.OnMouseEnter(e);_hover=true;Invalidate();}
        protected override void OnMouseLeave(EventArgs e){base.OnMouseLeave(e);_hover=false;Invalidate();}
        protected override void OnMouseDown(MouseEventArgs e){base.OnMouseDown(e);_pressed=e.Button==MouseButtons.Left;Invalidate();}
        protected override void OnMouseUp(MouseEventArgs e){base.OnMouseUp(e);_pressed=false;Invalidate();}
        protected override void OnMouseCaptureChanged(EventArgs e){base.OnMouseCaptureChanged(e);if(!Capture){_pressed=false;Invalidate();}}
        protected override void OnGotFocus(EventArgs e){base.OnGotFocus(e);Invalidate();}
        protected override void OnLostFocus(EventArgs e){base.OnLostFocus(e);Invalidate();}
        protected override void OnPaint(PaintEventArgs e)
        {
            DrawCaptionButton(e.Graphics,ClientRectangle,_owner.CurrentPalette,_owner._chromeEra,_action,
                _owner.ActiveCaption,_hover,_pressed,_owner.WindowState==FormWindowState.Maximized,Focused,_owner.D(3));
        }
    }

    // Authored era-specific dimensions and glyph geometry in 96-DPI units.
    // Shared by real windows and previews, not extracted Microsoft artwork.
    internal sealed record CaptionMetrics(int Width,int Height,int Gap,int Top,float Glyph,float Stroke,int RestoreOffset,int MinY,bool HeavyTop,bool RoundedGlyph);
    internal static CaptionMetrics CaptionMetricsFor(string era,CaptionAction action)
    {
        bool close=action==CaptionAction.Close;
        return era switch
        {
            "XP"=>new(23,23,2,3,11,2.1f,3,3,true,false),
            "Vista"=>new(close?47:28,20,0,0,9,1.8f,3,3,true,false),
            "7"=>new(close?46:30,21,0,0,10,1.7f,3,3,false,false),
            "8"=>new(close?45:30,24,0,0,10,1.5f,3,3,false,false),
            "10"=>new(46,30,0,0,10,1f,2,0,false,false),
            "11"=>new(46,32,0,0,10,1f,2,0,false,true),
            _=>new(44,34,3,2,12,1.7f,3,1,false,true)
        };
    }

    internal static void DrawCaptionButton(Graphics g,Rectangle bounds,Palette p,string era,CaptionAction action,bool active,
        bool hover=false,bool pressed=false,bool maximized=false,bool focused=false,int radius=3,SpectrumShellStyle.Palette? spectrumPalette=null)
    {
        var state=g.Save();
        try
        {
            g.TranslateTransform(bounds.X,bounds.Y);
            var r=new Rectangle(0,0,bounds.Width,bounds.Height);
            if(r.Width<4||r.Height<4)return;
            bool close=action==CaptionAction.Close;
            // Explicit palette is used only by the component evidence exporter.
            bool high=SystemInformation.HighContrast&&!(era=="Opsis"&&spectrumPalette!=null);
            bool xp=!high&&era=="XP",aero=!high&&era is ("Vista" or "7");
            bool eight=!high&&era=="8",modern=!high&&era is ("10" or "11"),spectrum=!high&&era=="Opsis";
            var metrics=CaptionMetricsFor(era,action);
            using(var bg=new SolidBrush(p.Bottom))g.FillRectangle(bg,r);
            Color top=p.Top,bottom=p.Bottom,ink=p.Ink;
            if(xp)
            {
                top=close?Color.FromArgb(248,159,115):Color.FromArgb(128,183,255);
                bottom=close?Color.FromArgb(196,47,19):Color.FromArgb(27,85,198);ink=Color.White;
            }
            else if(aero)
            {
                bool vista=era=="Vista";
                top=close?Color.FromArgb(241,178,162):vista?Color.FromArgb(173,207,230):Color.FromArgb(224,241,253);
                bottom=close?Color.FromArgb(159,44,35):vista?Color.FromArgb(57,94,124):Color.FromArgb(104,150,192);
                ink=Color.White;
            }
            if(eight)
            {
                top=bottom=close&&(active||hover||pressed)?Color.FromArgb(pressed?155:196,46,43):p.Bottom;
                ink=close&&(active||hover||pressed)?Color.White:p.Ink;
            }
            if(high)
            {
                top=bottom=hover||pressed?SystemColors.Highlight:SystemColors.Control;
                ink=hover||pressed?SystemColors.HighlightText:SystemColors.ControlText;
            }
            else if(hover||pressed)
            {
                if(modern)
                {
                    top=bottom=close?Color.FromArgb(pressed?179:232,17,35):WindowsAeroEffects.Blend(p.Bottom,p.Ink,pressed?17:9);
                    if(close)ink=Color.White;
                }
                else if(eight)
                {
                    if(!close)top=bottom=WindowsAeroEffects.Blend(p.Bottom,Color.Black,pressed?27:13);
                }
                else if(aero&&!close)
                {
                    top=Color.FromArgb(171,233,255);
                    bottom=Color.FromArgb(pressed?29:51,pressed?109:172,pressed?159:235);
                }
                else if(close){top=Color.FromArgb(238,78,65);bottom=Color.FromArgb(188,24,29);ink=Color.White;}
                else {top=pressed?ControlPaint.Dark(top,.15f):ControlPaint.Light(top,.28f);bottom=pressed?ControlPaint.Dark(bottom,.15f):ControlPaint.Light(bottom,.18f);}
            }
            if(!high && !active && !hover && !pressed)
            {
                if(modern||eight)ink=WindowsAeroEffects.Blend(ink,bottom,40);
                else if(aero)
                {
                    top=WindowsAeroEffects.Blend(top,p.Top,65);
                    bottom=WindowsAeroEffects.Blend(bottom,p.Bottom,75);
                    ink=Color.FromArgb(210,225,232);
                }
                else
                {
                    top=Color.FromArgb((top.R+170)/2,(top.G+170)/2,(top.B+170)/2);
                    bottom=Color.FromArgb((bottom.R+140)/2,(bottom.G+140)/2,(bottom.B+140)/2);
                }
            }
            if(spectrum)
            {
                var s=spectrumPalette??SpectrumShellStyle.Current;
                var face=Rectangle.Inflate(r,-2,-2);
                if(face.Width>2&&face.Height>2)
                {
                    Color color=close&&(hover||pressed)?Color.FromArgb(166,28,63):pressed?s.Selected:hover?s.Hover:active?s.Surface:s.Base;
                    ink=close&&(hover||pressed)?Color.White:s.Ink;bottom=color;
                    using var shape=UiTheme.RoundedPath(face,Math.Max(1,Math.Min(radius,Math.Min(face.Width,face.Height)/3)));
                    using var fill=new SolidBrush(color);using var border=new Pen(hover||focused?s.Cyan:s.Edge);
                    g.SmoothingMode=SmoothingMode.AntiAlias;g.FillPath(fill,shape);g.DrawPath(border,shape);
                }
            }
            else if(high)
            {
                using var fill=new SolidBrush(bottom);
                g.FillRectangle(fill,r);
                using var outline=new Pen(SystemColors.WindowText);
                g.DrawRectangle(outline,0,0,r.Width-1,r.Height-1);
            }
            else if(xp)
            {
                var face=Rectangle.Inflate(r,-1,-1);
                using var shape=UiTheme.RoundedPath(face,Math.Max(2,radius));
                using var fill=new LinearGradientBrush(face,top,bottom,90f);
                g.SmoothingMode=SmoothingMode.AntiAlias;g.FillPath(fill,shape);
                using var line=new Pen(Color.FromArgb(225,Color.White));g.DrawPath(line,shape);
            }
            else
            {
                if(modern||eight){using var solid=new SolidBrush(bottom);g.FillRectangle(solid,r);}
                else {using var fill=new LinearGradientBrush(r,top,bottom,90f);g.FillRectangle(fill,r);}
                if(aero)
                {
                    using var line=new Pen(p.Edge);g.DrawRectangle(line,0,0,r.Width-1,r.Height-1);
                    var shineRect=new Rectangle(1,1,Math.Max(1,r.Width-2),Math.Max(1,r.Height/2-1));
                    using var shine=new LinearGradientBrush(shineRect,Color.FromArgb(era=="Vista"?125:85,Color.White),Color.FromArgb(0,Color.White),90f);
                    g.FillRectangle(shine,shineRect);
                }
            }
            float scale=Math.Min(r.Width/(float)metrics.Width,r.Height/(float)metrics.Height);
            float size=Math.Max(2,Math.Min(metrics.Glyph*scale,Math.Min(r.Width,r.Height)-4));
            float half=size/2,cx=r.Width/2f,cy=r.Height/2f;
            bool rounded=metrics.RoundedGlyph&&!high;
            g.SmoothingMode=rounded?SmoothingMode.AntiAlias:SmoothingMode.None;
            using var pen=new Pen(ink,Math.Max(.75f,metrics.Stroke*scale)){LineJoin=rounded?LineJoin.Round:LineJoin.Miter};
            if(close)
            {
                g.DrawLine(pen,cx-half,cy-half,cx+half,cy+half);
                g.DrawLine(pen,cx+half,cy-half,cx-half,cy+half);
            }
            else if(action==CaptionAction.Minimize)
            {
                float y=cy+Math.Min(half,metrics.MinY*scale);
                g.DrawLine(pen,cx-half,y,cx+half,y);
            }
            else
            {
                void Front(float x,float y,float side)
                {
                    if(rounded&&side>=4)
                    {
                        using var outline=UiTheme.RoundedPath(Rectangle.Round(new RectangleF(x,y,side,side)),Math.Max(1,(int)Math.Round(scale)));
                        g.DrawPath(pen,outline);
                    }
                    else g.DrawRectangle(pen,x,y,side,side);
                    if(metrics.HeavyTop)g.DrawLine(pen,x,y+Math.Max(1,scale),x+side,y+Math.Max(1,scale));
                }
                if(maximized)
                {
                    float offset=Math.Max(1,metrics.RestoreOffset*scale),side=Math.Max(2,size-offset);
                    float left=cx-(side+offset)/2,frontTop=cy-(side+offset)/2+offset;
                    float backLeft=left+offset,backTop=frontTop-offset;
                    g.DrawLines(pen,new[]{new PointF(backLeft,frontTop),new PointF(backLeft,backTop),new PointF(backLeft+side,backTop),new PointF(backLeft+side,backTop+side),new PointF(left+side,backTop+side)});
                    Front(left,frontTop,side);
                }
                else Front(cx-half,cy-half,size);
            }
            if(focused&&r.Width>6&&r.Height>6)ControlPaint.DrawFocusRectangle(g,Rectangle.Inflate(r,-3,-3),ink,bottom);
        }
        finally{g.Restore(state);}
    }

    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int size);
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr hwnd,int message,IntPtr wParam,IntPtr lParam);
    [DllImport("user32.dll")] private static extern IntPtr GetSystemMenu(IntPtr hwnd,bool revert);
    [DllImport("user32.dll")] private static extern uint TrackPopupMenuEx(IntPtr menu,uint flags,int x,int y,IntPtr hwnd,IntPtr reserved);
}
