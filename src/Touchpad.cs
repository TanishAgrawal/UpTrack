using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.ComponentModel;

// Precision Touchpad raw input. Only a single, confident contact can start a stroke.
internal sealed partial class Touchpad
{
    [StructLayout(LayoutKind.Sequential)]
    struct Registration { public ushort Page, Usage; public uint Flags; public IntPtr Target; }
    [StructLayout(LayoutKind.Sequential)]
    struct Device { public IntPtr Handle; public uint Type; }
    [StructLayout(LayoutKind.Explicit, Size=72)]
    struct ValueCap {
        [FieldOffset(0)] public ushort Page;
        [FieldOffset(2)] public byte Report;
        [FieldOffset(6)] public ushort Link;
        [FieldOffset(40)] public int Min;
        [FieldOffset(44)] public int Max;
        [FieldOffset(56)] public ushort Usage;
    }
    [DllImport("user32.dll",SetLastError=true)] static extern bool RegisterRawInputDevices(Registration[] regs, uint count, uint size);
    [DllImport("user32.dll")] static extern uint GetRawInputDeviceList([Out] Device[] list, ref uint n, uint size);
    [DllImport("user32.dll")] static extern uint GetRawInputDeviceInfoW(IntPtr h, uint type, [Out] byte[] data, ref uint n);
    [DllImport("user32.dll")] static extern uint GetRawInputData(IntPtr h, uint cmd, [Out] byte[] data, ref uint n, uint header);
    [DllImport("hid.dll")] static extern int HidP_GetCaps(byte[] prep, [Out] ushort[] caps);
    [DllImport("hid.dll")] static extern int HidP_GetValueCaps(int type,[Out] ValueCap[] caps,ref ushort count,byte[] prep);
    [DllImport("hid.dll")] static extern int HidP_GetUsageValue(int type,ushort page,ushort link,ushort usage,out uint value,byte[] prep,byte[] report,uint length);
    [DllImport("hid.dll")] static extern int HidP_GetUsages(int type,ushort page,ushort link,[Out] ushort[] usages,ref uint count,byte[] prep,byte[] report,uint length);
    const int Success=0x110000;
    const uint Preparsed=0x20000005;
    class Pad {
        public ValueCap X,Y;
        public byte[] Data, Report;
        readonly ushort[] flags=new ushort[32];
        public bool Value(ushort page,ushort link,ushort usage,out uint v) {
            return HidP_GetUsageValue(0,page,link,usage,out v,Data,Report,(uint)Report.Length)==Success;
        }
        public void Parse(Action<int,double,double> emit) {
            if(Report[0]!=X.Report) return;
            uint count,x,y;
            if(!Value(13,0,0x54,out count)) return;
            // A zero count is a continuation in hybrid mode. The first packet already cancelled multi-touch.
            if(count==0) return;
            if(count>1) { emit(-1,0,0); return; }
            uint n=(uint)flags.Length;
            if(HidP_GetUsages(0,13,X.Link,flags,ref n,Data,Report,(uint)Report.Length)!=Success) return;
            bool tip=false, confident=false;
            for(int i=0;i<n;i++){ tip |= flags[i]==0x42; confident |= flags[i]==0x47; }
            if(!tip) { emit(0,0,0); return; }
            if(!confident || !Value(1,X.Link,0x30,out x) || !Value(1,Y.Link,0x31,out y)) {emit(-1,0,0);return;}
            emit(1,Normalize(x,X),Normalize(y,Y));
        }
        static double Normalize(uint p,ValueCap c) {return Math.Max(0,Math.Min(1,((double)p-c.Min)/(c.Max-c.Min)));}
    }
    readonly Dictionary<IntPtr,Pad> pads=new Dictionary<IntPtr,Pad>();
    readonly byte[] packet=new byte[65536];
    public string Description="No Precision Touchpad detected";
    public void Register(IntPtr window) {
        var r=new Registration{Page=13,Usage=5,Flags=0x2100,Target=window};
        if(!RegisterRawInputDevices(new[]{r},1,(uint)Marshal.SizeOf(r))) throw new Win32Exception();
        RegisterFn(window);
    }
    public void Scan() {
        pads.Clear();fnSources.Clear();
        Description="No Precision Touchpad detected";
        uint count=0,size=(uint)Marshal.SizeOf(typeof(Device));
        GetRawInputDeviceList(null,ref count,size);
        Device[] ds=new Device[count];
        uint read=GetRawInputDeviceList(ds,ref count,size);
        if(read==uint.MaxValue) return;
        for(int i=0;i<read;i++) if(ds[i].Type==2) Add(ds[i].Handle);
    }
    void Add(IntPtr handle) {
        uint n=0;
        if(GetRawInputDeviceInfoW(handle,Preparsed,null,ref n)!=0 || n==0) return;
        var data=new byte[n];
        if(GetRawInputDeviceInfoW(handle,Preparsed,data,ref n)==uint.MaxValue) return;
        ushort[] info=new ushort[32];
        if(HidP_GetCaps(data,info)!=Success)return;
        if(info[0]==SystemControl && info[1]==DesktopPage){AddFn(handle,data,info);return;}
        if(info[0]!=5 || info[1]!=13)return;
        ushort total=info[24]; // HIDP_CAPS.NumberInputValueCaps
        var caps=new ValueCap[total];
        if(HidP_GetValueCaps(0,caps,ref total,data)!=Success) return;
        foreach(var x in caps) if(x.Page==1 && x.Usage==0x30 && x.Max>x.Min)
        foreach(var y in caps) if(y.Page==1 && y.Usage==0x31 && y.Link==x.Link && y.Max>y.Min) {
            pads[handle]=new Pad{Data=data,X=x,Y=y,Report=new byte[info[2]]};
            Description="Precision Touchpad  ·  "+(x.Max-x.Min)+" × "+(y.Max-y.Min);
            return;
        }
        Description="Touchpad found, no coordinates ("+total+" fields)";
    }
    public void Input(IntPtr raw,Action<int,double,double> emit) {
        uint n=(uint)packet.Length;
        const int header=24; // x64
        uint len=GetRawInputData(raw,0x10000003,packet,ref n,header);
        if(len==uint.MaxValue || len<header+8 || BitConverter.ToInt32(packet,0)!=2) return;
        Pad pad;
        var handle=new IntPtr(BitConverter.ToInt64(packet,8));
        FnSource fn;
        if(!pads.TryGetValue(handle,out pad)){
            if(!fnSources.TryGetValue(handle,out fn))return;
        }else fn=null;
        byte[] report=pad==null?fn.Report:pad.Report;
        int size=BitConverter.ToInt32(packet,header), count=BitConverter.ToInt32(packet,header+4);
        if(size!=report.Length || size<1 || count>(len-header-8)/size) return;
        for(int i=0;i<count;i++) {
            Buffer.BlockCopy(packet,header+8+i*size,report,0,size);
            if(fn!=null)fn.Read();else pad.Parse(emit);
        }
    }
}
