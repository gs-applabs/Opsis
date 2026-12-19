using System;
using System.Net.NetworkInformation;
using System.Threading.Tasks;
using System.Windows.Forms;
using NAudio.CoreAudioApi;

namespace MotionDesk.UI;

// No network requests, no additional timer, and at most one read in flight
// across all taskbar monitors. Audio reads never change endpoint properties.
internal static class HistoricalTrayStatus
{
    internal enum LinkKind { Unknown, Wired, Wireless, Mixed }
    internal sealed record Snapshot(int? BatteryPercent,bool Charging,bool? NetworkAvailable,
        int? VolumePercent=null,bool? Muted=null,LinkKind Link=LinkKind.Unknown)
    {
        internal static Snapshot Unknown {get;}=new(null,false,null);
    }
    private static readonly object Gate=new();
    private static Task<Snapshot>? _pending;
    private static Snapshot _last=Snapshot.Unknown;
    private static long _started,_completed;
    internal static int? BatteryPercent(BatteryChargeStatus state,float fraction)
    {
        if(state==BatteryChargeStatus.Unknown||state.HasFlag(BatteryChargeStatus.NoSystemBattery)||
            !float.IsFinite(fraction)||fraction<0f||fraction>1f)return null;
        return (int)Math.Round(fraction*100);
    }
    internal static int? VolumePercent(float fraction)
        =>float.IsFinite(fraction)&&fraction>=0f&&fraction<=1f?(int)Math.Round(fraction*100):null;
    internal static LinkKind ClassifyLink(bool wired,bool wireless)
        =>wired&&wireless?LinkKind.Mixed:wired?LinkKind.Wired:wireless?LinkKind.Wireless:LinkKind.Unknown;
    internal static Snapshot Read()
    {
        lock(Gate)
        {
            long now=Environment.TickCount64;
            if(_pending is {IsCompleted:true} finished)
            {
                if(finished.IsCompletedSuccessfully){_last=finished.Result;_completed=now;}
                else{_ = finished.Exception;_last=Snapshot.Unknown;_completed=0;}
                _pending=null;
            }
            if(_pending==null&&(_started==0||now-_started>=5000))
            {
                _started=now;
                _pending=Task.Run(ReadLocal);
            }
            return _completed!=0&&now-_completed<=15000?_last:Snapshot.Unknown;
        }
    }
    private static Snapshot ReadLocal()
    {
        int? percent=null,volume=null;bool charging=false;bool? network=null,muted=null;
        LinkKind link=LinkKind.Unknown;
        try
        {
            var power=SystemInformation.PowerStatus;
            var state=power.BatteryChargeStatus;
            percent=BatteryPercent(state,power.BatteryLifePercent);
            charging=percent.HasValue&&state.HasFlag(BatteryChargeStatus.Charging);
        }
        catch(InvalidOperationException){}
        catch(System.ComponentModel.Win32Exception){}
        try
        {
            network=NetworkInterface.GetIsNetworkAvailable();
            bool wired=false,wireless=false;
            foreach(var adapter in NetworkInterface.GetAllNetworkInterfaces())
            {
                if(adapter.OperationalStatus!=OperationalStatus.Up)continue;
                wired|=adapter.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.GigabitEthernet or NetworkInterfaceType.FastEthernetFx or NetworkInterfaceType.FastEthernetT;
                wireless|=adapter.NetworkInterfaceType==NetworkInterfaceType.Wireless80211;
            }
            if(network==true)link=ClassifyLink(wired,wireless);
        }
        catch(NetworkInformationException){}
        catch(PlatformNotSupportedException){}
        try
        {
            using var enumerator=new MMDeviceEnumerator();
            using var device=enumerator.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);
            var endpoint=device.AudioEndpointVolume;
            volume=VolumePercent(endpoint.MasterVolumeLevelScalar);
            muted=endpoint.Mute;
        }
        catch(Exception ex) when(ex is System.Runtime.InteropServices.COMException or InvalidOperationException or System.ComponentModel.Win32Exception or ArgumentException or NotSupportedException){}
        return new(percent,charging,network,volume,muted,link);
    }
}
