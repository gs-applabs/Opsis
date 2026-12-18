using System;
using System.Net.NetworkInformation;
using System.Windows.Forms;

namespace MotionDesk.UI;

// No network requests, no additional timer; the existing taskbar refresh
// samples local OS state. Unknown and absent battery are not zero charge.
internal static class HistoricalTrayStatus
{
    internal sealed record Snapshot(int? BatteryPercent,bool Charging,bool? NetworkAvailable)
    {
        internal static Snapshot Unknown {get;}=new(null,false,null);
    }
    internal static int? BatteryPercent(BatteryChargeStatus state,float fraction)
    {
        if(state==BatteryChargeStatus.Unknown||state.HasFlag(BatteryChargeStatus.NoSystemBattery)||
            !float.IsFinite(fraction)||fraction<0f||fraction>1f)return null;
        return (int)Math.Round(fraction*100);
    }
    internal static Snapshot Read()
    {
        int? percent=null;bool charging=false;bool? network=null;
        try
        {
            var power=SystemInformation.PowerStatus;
            var state=power.BatteryChargeStatus;
            percent=BatteryPercent(state,power.BatteryLifePercent);
            charging=percent.HasValue&&state.HasFlag(BatteryChargeStatus.Charging);
        }
        catch(InvalidOperationException){}
        catch(System.ComponentModel.Win32Exception){}
        try {network=NetworkInterface.GetIsNetworkAvailable();}
        catch(NetworkInformationException){}
        catch(PlatformNotSupportedException){}
        return new(percent,charging,network);
    }
}
