using System.Drawing;
using System.Windows.Forms;

namespace MotionDesk.UI;

// Historical companion controls. Standard WinForms interaction remains in
// charge of focus, keyboard, disabled state and accessibility.
internal static class EraExplorerControls
{
    internal static void Apply(Button button,string era,bool high)
    {
        if(button is EraCommandButton historical) historical.SetProfile(era,high);
        if(high){button.FlatStyle=FlatStyle.Standard;button.UseVisualStyleBackColor=true;return;}
        if(era=="Opsis"){button.FlatStyle=FlatStyle.Flat;button.UseVisualStyleBackColor=false;
            button.BackColor=UiTheme.Surface;button.ForeColor=UiTheme.TextPrimary;
            button.FlatAppearance.BorderColor=UiTheme.Border;return;}
        bool classic=era is "XP" or "Vista" or "7";
        button.FlatStyle=classic&&button is not EraCommandButton?FlatStyle.Standard:FlatStyle.Flat;
        button.UseVisualStyleBackColor=false;
        button.ForeColor=Color.FromArgb(25,34,45);
        button.BackColor=era switch
        {
            "XP"=>Color.FromArgb(236,233,216),"Vista"=>Color.FromArgb(233,241,247),
            "7"=>Color.FromArgb(235,243,250),"8"=>Color.FromArgb(239,243,246),
            "10"=>Color.FromArgb(250,250,250),_=>Color.FromArgb(249,250,252)
        };
        button.FlatAppearance.BorderSize=era=="11"?0:1;
        button.FlatAppearance.BorderColor=Color.FromArgb(153,170,184);
        button.FlatAppearance.MouseOverBackColor=Color.FromArgb(222,238,251);
        button.FlatAppearance.MouseDownBackColor=Color.FromArgb(191,220,246);
    }
}
