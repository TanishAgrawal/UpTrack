using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Input;
using System.Threading.Tasks;
using System.IO;

internal sealed class Desktop : IDisposable {
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] static extern IntPtr SetWindowsHookExW(int id,Hook callback,IntPtr module,uint thread);
    [DllImport("kernel32.dll")] static extern IntPtr GetModuleHandle(string name);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr handle);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h,int code,IntPtr message,IntPtr data);
    [DllImport("user32.dll")] static extern uint SendInput(uint count,Input[] events,int size);
    [StructLayout(LayoutKind.Explicit,Size=40)]
    struct Input {
        [FieldOffset(0)] public uint type;
        [FieldOffset(8)] public ushort key;
        [FieldOffset(12)] public uint flags;
        [FieldOffset(16)] public int delta;
        [FieldOffset(20)] public uint mouseFlags;
    }
    delegate IntPtr Hook(int code,IntPtr message,IntPtr data);
    readonly Hook callback;
    IntPtr hook;
    public bool Freeze, BlockClicks;
    public int Hold {get;set;}
    public Func<bool> HoldDown;
    bool swallowed;
    long expires;
    static long Now {get{return Stopwatch.GetTimestamp()*1000/Stopwatch.Frequency;}}
    public Desktop(){ callback=Mouse; }
    public bool Start(){
        if(hook==IntPtr.Zero) hook=SetWindowsHookExW(14,callback,GetModuleHandle(null),0);
        return hook!=IntPtr.Zero;
    }
    public void Guard(bool clicks) {Freeze=true;BlockClicks=clicks;expires=Now+280;}
    public void Reset(bool grace){
        Freeze=false;
        BlockClicks=grace;
        expires=grace?Now+70:0;
    }
    public void Dispose(){if(hook!=IntPtr.Zero) UnhookWindowsHookEx(hook);hook=IntPtr.Zero;}
    IntPtr Mouse(int code,IntPtr message,IntPtr data){
        if(code>=0){
            int msg=message.ToInt32();
            if(msg==0x202 && swallowed){swallowed=false;return new IntPtr(1);}
            if(Now<expires && HoldDown!=null && HoldDown()){
                if(Freeze && msg==0x200) return new IntPtr(1);
                if(BlockClicks && msg==0x201){swallowed=true;return new IntPtr(1);}
            }
        }
        return CallNextHookEx(hook,code,message,data);
    }
    public static bool Down(int key){return key>0 && (GetAsyncKeyState(key)&0x8000)!=0;}
    public static string KeyName(int key){return key==Settings.Fn?"Fn":key==0?"Pick a key":KeyInterop.KeyFromVirtualKey(key).ToString().Replace("RightCtrl","Right Ctrl").Replace("LeftCtrl","Left Ctrl");}
    static Input KeyEvent(int vk,bool up){
        bool extended=vk==163 || vk==165 || (vk>=33 && vk<=46) || vk==91 || vk==92 || (vk>=166 && vk<=183);
        return new Input{type=1,key=(ushort)vk,flags=(up?2u:0u)|(extended?1u:0u)};
    }
    static int[] Parse(string keys){
        var result=new List<int>();
        foreach(string token in keys.Split('+')){
            string part=token.Trim();
            if(part.Equals("Win",StringComparison.OrdinalIgnoreCase)) part="LWin";
            if(part.Equals("Ctrl",StringComparison.OrdinalIgnoreCase)) part="LeftCtrl";
            if(part.Equals("Alt",StringComparison.OrdinalIgnoreCase)) part="LeftAlt";
            if(part.Equals("Shift",StringComparison.OrdinalIgnoreCase)) part="LeftShift";
            if(part.Length==1 && char.IsDigit(part[0])) part="D"+part;
            Key k;
            if(!Enum.TryParse<Key>(part,true,out k) || !Enum.IsDefined(typeof(Key),k) || KeyInterop.VirtualKeyFromKey(k)<=0)
                throw new ArgumentException("Use a shortcut such as Ctrl+Shift+T");
            result.Add(KeyInterop.VirtualKeyFromKey(k));
        }
        return result.ToArray();
    }
    public static void Validate(BindingAction a){
        if(a.Kind=="Shortcut") Parse(a.Value);
        if(a.Kind=="Open app" && (!Path.IsPathRooted(a.Value) || !File.Exists(a.Value) || !a.Value.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))) throw new ArgumentException("Pick an existing .exe file");
        if(a.Kind=="Open website"){
            Uri uri;
            if(!Uri.TryCreate(a.Value,UriKind.Absolute,out uri) || (uri.Scheme!="https" && uri.Scheme!="http")) throw new ArgumentException("Enter an https:// or http:// address");
        }
    }
    void Send(int wheel,params int[] keys){
        var seq=new List<Input>();
        // Keep the hold modifier out of the application's shortcut. Send the whole chord atomically.
        bool held=Down(Hold) && (Hold>=160 && Hold<=165 || Hold==91 || Hold==92);
        if(held) seq.Add(KeyEvent(Hold,true));
        foreach(int key in keys)seq.Add(KeyEvent(key,false));
        if(wheel!=0) seq.Add(new Input{type=0,delta=wheel,mouseFlags=0x800});
        foreach(int key in keys.Reverse())seq.Add(KeyEvent(key,true));
        if(held)seq.Add(KeyEvent(Hold,false));
        if(SendInput((uint)seq.Count,seq.ToArray(),40)!=seq.Count) throw new InvalidOperationException("Windows blocked the shortcut");
    }
    public async Task<string> Run(BindingAction a,Layout m) {
        Validate(a);
        int sign=a.Kind.EndsWith("down")||a.Kind=="Seek back"?-1:1;
        switch(a.Kind) {
            case "Volume up": case "Volume down":return "Volume   "+Media.Audio(sign*m.VolumeStep)+"%";
            case "Brightness up": case "Brightness down":return "Brightness   "+await Task.Run(()=>Media.Brightness(sign*m.BrightnessStep))+"%";
            case "Seek forward": case "Seek back":return await Media.Seek(sign*m.SeekSeconds);
            case "Mute":Send(0,173);break;
            case "Play / pause":Send(0,179);break;
            case "Next track":Send(0,176);break;
            case "Previous track":Send(0,177);break;
            case "Show desktop":Send(0,91,68);break;
            case "Snipping Tool":Send(0,91,160,83);break;
            case "Task View":Send(0,91,9);break;
            case "Notepad":Process.Start(Path.Combine(Environment.SystemDirectory,"notepad.exe"));break;
            case "Shortcut":Send(0,Parse(a.Value));break;
            case "Open website":case "Open app":Process.Start(new ProcessStartInfo(a.Value){UseShellExecute=true});break;
            case "Scroll up":case "Scroll down":Send(sign*120);break;
            case "Zoom in":Send(120,162);break;
            case "Zoom out":Send(-120,162);break;
            case "Next tab":Send(0,162,9);break;
            case "Previous tab":Send(0,162,160,9);break;
        }
        return a.ToString();
    }
}
