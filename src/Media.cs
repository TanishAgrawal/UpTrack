using System;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Windows.Media.Control;

internal static class Media {
    [ComImport,Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class Devices {}
    [ComImport,Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Enumerator {
        void EnumAudioEndpoints();
        void Default(int flow,int role,out Device d);
    }
    [ComImport,Guid("D666063F-1587-4E43-81F1-B948E807363F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Device {
        void Activate(ref Guid id,uint context,IntPtr options,[MarshalAs(UnmanagedType.Interface)] out Volume vol);
    }
    [ComImport,Guid("5CDF2C82-841E-4546-9722-0CF74078229A"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Volume {
        void Register();void Unregister();void Channels();void SetDb();
        void Set(float scalar,ref Guid ctx);
        void GetDb();void Get(out float scalar);
    }
    public static int Audio(int delta){
        var devices=(Enumerator)new Devices();
        Device d=null; Volume vol=null;
        try {
            devices.Default(0,1,out d);
            Guid id=typeof(Volume).GUID,ctx=Guid.Empty;
            d.Activate(ref id,23,IntPtr.Zero,out vol);
            float level;
            vol.Get(out level);
            int value=Math.Min(100,Math.Max(0,(int)Math.Round(level*100)+delta));
            if(delta!=0) vol.Set(value/100f,ref ctx);
            return value;
        } finally {
            if(vol!=null) Marshal.ReleaseComObject(vol);
            if(d!=null) Marshal.ReleaseComObject(d);
            Marshal.ReleaseComObject(devices);
        }
    }
    public static int Brightness(int delta){
        int current=-1;
        using(var query=new ManagementObjectSearcher(@"root\wmi","SELECT * FROM WmiMonitorBrightness WHERE Active=TRUE"))
        using(var rows=query.Get()) foreach(ManagementObject row in rows) using(row) {current=(byte)row["CurrentBrightness"];break;}
        if(current<0) throw new InvalidOperationException("No adjustable internal display");
        if(delta==0) return current;
        var level=(byte)Math.Max(0,Math.Min(100,current+delta));
        using(var query=new ManagementObjectSearcher(@"root\wmi","SELECT * FROM WmiMonitorBrightnessMethods WHERE Active=TRUE"))
        using(var rows=query.Get()) foreach(ManagementObject row in rows) using(row){
            if(Convert.ToUInt32(row.InvokeMethod("WmiSetBrightness",new object[]{0u,level}))==0) return level;
        }
        throw new InvalidOperationException("Display refused brightness change");
    }
    static GlobalSystemMediaTransportControlsSessionManager manager;
    static async Task<T> Complete<T>(Windows.Foundation.IAsyncOperation<T> op){
        var info=(Windows.Foundation.IAsyncInfo)op;
        for(int i=0;i<200 && info.Status==Windows.Foundation.AsyncStatus.Started;i++) await Task.Delay(15);
        if(info.Status==Windows.Foundation.AsyncStatus.Started){info.Cancel(); throw new TimeoutException("Media session timed out");}
        try {return op.GetResults();} finally {info.Close();}
    }
    static long lastTarget;
    static DateTime lastChange;
    static string source;
    public static async Task Connect(){
        if(manager==null) manager=await Complete<GlobalSystemMediaTransportControlsSessionManager>(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
    }
    public static async Task<string> Seek(int seconds){
        await Connect();
        var s=manager.GetCurrentSession();
        if(s==null || !s.GetPlaybackInfo().Controls.IsPlaybackPositionEnabled) return "No seekable media session";
        var t=s.GetTimelineProperties();
        long position=t.Position.Ticks;
        if(source==s.SourceAppUserModelId && (DateTime.UtcNow-lastChange).TotalSeconds<.7) position=lastTarget;
        else if(s.GetPlaybackInfo().PlaybackStatus==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing)
            position+=Math.Max(0,(DateTimeOffset.UtcNow-t.LastUpdatedTime).Ticks);
        long upper=t.MaxSeekTime.Ticks>0?t.MaxSeekTime.Ticks:t.EndTime.Ticks;
        long target=Math.Max(t.MinSeekTime.Ticks,Math.Min(upper,position+TimeSpan.FromSeconds(seconds).Ticks));
        if(upper<=0 || !await Complete<bool>(s.TryChangePlaybackPositionAsync(target))) return "Player declined seek";
        source=s.SourceAppUserModelId; lastTarget=target; lastChange=DateTime.UtcNow;
        return "Seek  ·  "+TimeSpan.FromTicks(target).ToString(@"hh\:mm\:ss");
    }
}


