using System;
using System.Windows;
using Forms=System.Windows.Forms;

internal partial class App {
    // Raw input needs a stable handle even when the editor has never been opened.
    sealed class InputSink : Forms.NativeWindow {
        readonly App app;
        public InputSink(App app){
            this.app=app;
            CreateHandle(new Forms.CreateParams{Parent=new IntPtr(-3)}); // HWND_MESSAGE
        }
        protected override void WndProc(ref Forms.Message m){
            if(m.Msg==0xFE || m.Msg==0xFF){
                app.Messages(m.Msg,m.LParam);
            }
            base.WndProc(ref m);
        }
    }
    void StartTray(){
        sink=new InputSink(this);
        #if MEMORY
        registered=false;pad.Scan(); // No live input during synthetic measurements.
        #else
        try {pad.Register(sink.Handle);registered=true;pad.Scan();}
        catch(Exception err){pad.Description=err.Message;}
        #endif
        var menu=new Forms.ContextMenuStrip{ShowImageMargin=false};
        StyleMenu(menu);
        menu.Items.Add("Settings",null,(s,e)=>ShowSettings());
        menu.Items.Add("Pause",null,(s,e)=>Pause());
        menu.Items.Add("Quit",null,(s,e)=>Application.Current.Shutdown());
        tray=new Forms.NotifyIcon{Icon=new System.Drawing.Icon(typeof(App),"UpTrack.ico"),Text="UpTrack",ContextMenuStrip=menu};
        #if !MEMORY
        tray.Visible=true;
        #endif
        tray.MouseClick+=(s,e)=>{if(e.Button==Forms.MouseButtons.Left)ShowSettings();};
        timer.Tick+=(s,e)=>Tick();
        UpdateTimer();
    }
    void Pause(){
        cfg.Enabled=false;
        Reset();
        if(window==null){WriteSettings();return;}
        Save();
        if(page<0)Edit(selection,index);
    }
    void DisposeTray(){
        timer.Stop();
        desktop.Dispose();
        if(sink!=null)sink.DestroyHandle();
        if(tray!=null){
            tray.Visible=false;
            tray.ContextMenuStrip.Dispose();
            tray.Icon.Dispose();
            tray.Dispose();
            tray=null;
        }
    }
}
