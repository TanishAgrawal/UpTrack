using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

// Fn has no Windows virtual key. Read only the HID System Function Shift usage
// (Generic Desktop 0x97), never the Fn Lock toggle or ordinary keyboard input.
internal sealed partial class Touchpad {
    const ushort DesktopPage=1, SystemControl=0x80, FunctionShift=0x97;
    [DllImport("hid.dll")] static extern int HidP_GetSpecificButtonCaps(int type,ushort page,ushort link,ushort usage,
        [Out] ValueCap[] caps,ref ushort count,byte[] prep);
    [DllImport("hid.dll")] static extern int HidP_GetSpecificValueCaps(int type,ushort page,ushort link,ushort usage,
        [Out] ValueCap[] caps,ref ushort count,byte[] prep);

    // Button and value caps share the size and the ReportID and LinkCollection offsets.
    sealed class FnSource {
        public byte[] Data,Report;
        public ValueCap Field;
        public bool IsValue,Pressed;
        readonly ushort[] usages=new ushort[64];
        public void Read(){
            if(Report[0]!=Field.Report)return;
            if(IsValue){
                uint value;
                Pressed=HidP_GetUsageValue(0,DesktopPage,Field.Link,FunctionShift,out value,Data,Report,(uint)Report.Length)==Success && value==1;
            }else{
                uint count=(uint)usages.Length;
                Pressed=HidP_GetUsages(0,DesktopPage,Field.Link,usages,ref count,Data,Report,(uint)Report.Length)==Success
                    && HasFunctionShift(usages,(int)count);
            }
        }
    }
    static bool HasFunctionShift(ushort[] usages,int count){
        return Array.IndexOf(usages,FunctionShift,0,count)>=0;
    }
    readonly Dictionary<IntPtr,FnSource> fnSources=new Dictionary<IntPtr,FnSource>();
    bool fnRegistered;
    public bool FnAvailable {get{return fnRegistered && fnSources.Count!=0;}}
    public bool FnDown {get{
        if(FnAvailable)foreach(var source in fnSources.Values)if(source.Pressed)return true;
        return false;
    }}
    void RegisterFn(IntPtr window){
        var fn=new Registration{Page=DesktopPage,Usage=SystemControl,Flags=0x2100,Target=window};
        fnRegistered=RegisterRawInputDevices(new[]{fn},1,(uint)Marshal.SizeOf(fn));
    }
    void AddFn(IntPtr handle,byte[] data,ushort[] info){
        if(info[2]==0)return;
        for(int i=0;i<2;i++){
            ushort count=info[23+i];
            if(count==0)continue;
            var fields=new ValueCap[count];
            int status=i==0?HidP_GetSpecificButtonCaps(0,DesktopPage,0,FunctionShift,fields,ref count,data)
                           :HidP_GetSpecificValueCaps(0,DesktopPage,0,FunctionShift,fields,ref count,data);
            if(status!=Success || count==0)continue;
            fnSources[handle]=new FnSource{Data=data,Report=new byte[info[2]],Field=fields[0],IsValue=i==1};
            return;
        }
    }
}
