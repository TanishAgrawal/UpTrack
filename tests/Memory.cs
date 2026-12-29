using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;

class Memory {
    [STAThread] public static int Main(string[] args){return App.Profile(args);}
}

internal partial class App {
    sealed class MemorySettings:Settings { public override void Save(){} }
    static void Sample(string phase){
        using(var p=Process.GetCurrentProcess()){
            Console.WriteLine("{0}: resident {1:F1} MiB, private {2:F1} MiB, managed {3:F1} MiB, CPU {4:F3}s",
                phase,p.WorkingSet64/1048576.0,p.PrivateMemorySize64/1048576.0,GC.GetTotalMemory(false)/1048576.0,p.TotalProcessorTime.TotalSeconds);
        }
    }
    static void Pump(int ms){
        var frame=new DispatcherFrame();
        var clock=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(ms)};
        clock.Tick+=(s,e)=>{clock.Stop();frame.Continue=false;};
        clock.Start();Dispatcher.PushFrame(frame);
    }
    public static int Profile(string[] args){
        try{
            var application=CreateApplication();
            var settings=Settings.Parse(new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(new Settings{Guided=true,Enabled=true,Block=false}));
            var cfg=new MemorySettings{Guided=true,Enabled=true,Block=false,Overlay=args.Length==0?"Full map":args[0]};
            cfg.MainLayout=settings.MainLayout;
            var controller=new App(cfg);
            controller.StartTray();
            try{controller.Measure();}finally{controller.DisposeTray();}
            application.Shutdown();
            return 0;
        }catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
    void Measure(){
        Pump(1200);Sample("Tray");Pump(5000);Sample("Idle");
        timer.Stop();cfg.Enabled=false; // Practice dispatch never runs mapped actions.
        for(int round=0;round<3;round++){
            for(int i=0;i<40;i++){
                held=hookOK=true;active=layout;
                for(int j=0;j<60;j++){
                    double t=j/60.0;
                    if(i%3==0)ProcessContact(1,t,.08);
                    else if(i%3==1)ProcessContact(1,.95,.8-.5*t);
                    else ProcessContact(1,.5+.15*Math.Cos(t*6.28),.5+.19*Math.Sin(t*6.28));
                    if(j%20==19)Pump(1);
                }
                ProcessContact(0,0,0);Reset();
            }
            Sample("Gestures "+(round+1)*40);
        }
        if(window!=null || (overlay==null)!=(cfg.Overlay=="Off"))throw new Exception("Unexpected UI allocation");
        EnsureEditor();
        window.WindowStartupLocation=WindowStartupLocation.Manual;window.Left=-10000;window.ShowActivated=false;
        window.Show();Pump(500);Sample("Settings");
        window.Hide();Pump(500);Sample("Minimized");
        for(int i=0;i<10;i++){window.Show();Pump(20);window.Hide();}
        Pump(500);Sample("Reopened 10x");
        if(timer.IsEnabled || held || stroke!=null || (overlay!=null && overlay.IsVisible))
            throw new Exception("Paused tray retained active input or overlay");
        if(cfg.Overlay!="Off"){
            Console.WriteLine("Overlay frames: "+MapView.Frames);
            if(MapView.Frames<120)throw new Exception("Missing overlay renders");
        }

    }
}
