using System;
using System.Diagnostics;
using System.Threading;
using System.Reflection;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Threading;
using Forms=System.Windows.Forms;

internal partial class App {
    [STAThread] static void Main(string[] args){
        bool background=Array.IndexOf(args,"--startup")>=0;
        bool first;
        using(var mutex=new Mutex(true,@"Local\Trackpad.Windows.Local",out first)){
            if(!first){if(!background)MessageBox.Show("Trackpad is already running. Open it from its tray icon.");return;}
            try {
                var application=new Application{ShutdownMode=ShutdownMode.OnMainWindowClose};
                var controller=new App(Settings.Load());
                application.MainWindow=controller.window;
                if(background){
                    new WindowInteropHelper(controller.window).EnsureHandle();
                    application.Run();
                }else application.Run(controller.window);
                GC.KeepAlive(controller);
            }catch(Exception ex){MessageBox.Show(ex.GetBaseException().Message,"Trackpad");}
        }
    }
    readonly Window window;
    readonly Settings cfg;
    readonly MapView view=new MapView();
    readonly Touchpad pad=new Touchpad();
    readonly Desktop desktop=new Desktop();
    readonly Overlay overlay=new Overlay();
    readonly DispatcherTimer timer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(20)};
    Forms.NotifyIcon tray;
    bool held,contact,ignore,recordKey,busy,hookOK,registered;
    int page=-1;
    Layout layout,active;
    Stroke stroke;
    Slot training;
    readonly System.Collections.Generic.List<double[]> samples=new System.Collections.Generic.List<double[]>();
    DateTime started,lastInput;
    T Find<T>(string id) where T:FrameworkElement {return (T)window.FindName(id);}
    TextBlock Text(string name){return Find<TextBlock>(name);}
    Button Btn(string name){return Find<Button>(name);}
    StackPanel Panel(string name){return Find<StackPanel>(name);}
    StackPanel Left{get{return Panel("BottomLeft");}}
    StackPanel Right{get{return Panel("BottomRight");}}
    bool Practice {get{return page>=0 || !cfg.Enabled || training!=null;}}
    internal static Window LoadWindow(){
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Settings.xaml")) return (Window)XamlReader.Load(stream);
    }
    internal App(Settings settings){
        cfg=settings;layout=cfg.MainLayout;desktop.HoldDown=HoldDown;
        window=LoadWindow();
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Trackpad.ico")){
            var icon=new System.Windows.Media.Imaging.IconBitmapDecoder(stream,
                System.Windows.Media.Imaging.BitmapCreateOptions.PreservePixelFormat,
                System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
            window.Icon=icon.Frames[6];
        }
        double scale=Math.Min(1,Math.Min((SystemParameters.WorkArea.Width-20)/986,(SystemParameters.WorkArea.Height-20)/646));
        if(scale<1){
            ((FrameworkElement)window.Content).LayoutTransform=new ScaleTransform(scale,scale);
            window.Height*=scale;window.Width*=scale;
        }
        Find<Grid>("PadHost").Children.Add(view);
        Find<Grid>("TitleBar").MouseLeftButtonDown+=(s,e)=>{if(e.LeftButton==MouseButtonState.Pressed) window.DragMove();};
        Btn("Close").Click+=(s,e)=>window.Close();
        Btn("Min").Click+=(s,e)=>window.Hide();
        Btn("Guide").Click+=(s,e)=>Guide(0);
        ApplyTheme();
        Btn("Theme").Click+=(s,e)=>{
            cfg.LightTheme=!cfg.LightTheme;
            ApplyTheme();
            WriteSettings();
        };
        ConnectHistory();
        ConnectTools();
        window.PreviewKeyDown+=KeyPressed;
        window.IsVisibleChanged+=(s,e)=>UpdateTimer();
        window.SourceInitialized+=(s,e)=>{
            var handle=new WindowInteropHelper(window).Handle;
            HwndSource.FromHwnd(handle).AddHook(Messages);
            try {pad.Register(handle);registered=true;pad.Scan();}
            catch(Exception err){pad.Description=err.Message;}
            Text("Device").Text=pad.Description;
            if(page<0)Edit();else Guide(page);
            var trayMenu=new Forms.ContextMenuStrip{ShowImageMargin=false};
            StyleMenu(trayMenu);
            trayMenu.Items.Add("Settings",null,(a,b)=>ShowSettings());
            trayMenu.Items.Add("Pause",null,(a,b)=>{cfg.Enabled=false;Save();Reset();if(page<0) Edit(selection,index);});
            trayMenu.Items.Add("Quit",null,(a,b)=>window.Close());
            tray=new Forms.NotifyIcon{Icon=new System.Drawing.Icon(typeof(App),"Trackpad.ico"),Text="Trackpad",ContextMenuStrip=trayMenu,Visible=true};
            tray.MouseClick+=(a,b)=>{if(b.Button==Forms.MouseButtons.Left)ShowSettings();};
            timer.Tick+=(a,b)=>Tick(); UpdateTimer();
        };
        window.Closed+=(s,e)=>{
            timer.Stop();desktop.Dispose();overlay.Close();
            if(tray!=null){tray.Visible=false;tray.ContextMenuStrip.Dispose();tray.Icon.Dispose();tray.Dispose();}
        };
        if(!cfg.Guided) Guide(0);else Edit();
    }
    void ShowSettings(){window.Show();window.WindowState=WindowState.Normal;window.Activate();}
    void WriteSettings(){
        try{cfg.Save();}catch(Exception e){MessageBox.Show(window,e.Message,"Could not save settings");}
    }
    void Say(string message){
        Text("Feedback").Text=message;
        view.Message=message;
        view.InvalidateVisual();
        if(held && active!=null && active.HasAreas() && page<0 && training==null) overlay.Update(cfg.Overlay,active,stroke,message);
    }
    void Refresh(){
        UpdateTimer();
        view.Editing=page<0 && training==null && !held;
        if(!view.Editing){view.EndResize();CancelPlacement();}
        view.Map=held && active!=null?active:layout;
        view.Live=stroke;
        view.InvalidateVisual();
        Text("KeyLabel").Text=recordKey?"Listening…":HoldName;
        Text("MapLabel").Text=held?"LIVE":page>=0 && page<5?"DEMO   /   "+(page+1).ToString("00"):Practice?"PRACTICE":"ENABLED";
    }
    void Reset(){
        held=false;stroke=null;ignore=contact;active=null;
        desktop.Reset(false);desktop.Dispose();overlay.Hide();Refresh();
    }
    int HoldKey {get{return cfg.EffectiveKey(pad.FnAvailable);}}
    string HoldName {get{return Desktop.KeyName(HoldKey);}}
    bool HoldDown(){
        int key=HoldKey;
        return key==Settings.Fn?pad.FnDown:Desktop.Down(key);
    }
    void Poll(){
        bool down=!recordKey && HoldDown() && (page<0 || page>=5)
                  && (!Practice || window.IsActive);
        if(down==held) return;
        if(!down){Reset();return;}
        held=true;ignore=contact;active=layout;
        if(!active.HasAreas()){
            hookOK=false;Refresh();Say("All areas are off  /  drag a control onto the pad");return;
        }
        desktop.Hold=HoldKey;
        hookOK=!cfg.Block || desktop.Start();
        Refresh();
        Say(!hookOK?"Could not pause pointer input":Practice?"Practice  /  try a gesture":"Ready");
    }
    void UpdateTimer(){
        if(tray==null)return;
        bool demo=page>=0 && page<5 && window.IsVisible;
        var interval=TimeSpan.FromMilliseconds(held || demo?20:80);
        if(timer.Interval!=interval)timer.Interval=interval;
        timer.IsEnabled=window.IsVisible || !Practice;
    }
    void Tick(){
        Poll();
        if((DateTime.UtcNow-lastInput).TotalSeconds>1.4 && contact){
            stroke=null;contact=false;ignore=false;desktop.Reset(false);Refresh();
        }
        if(page>=0 && page<5 && window.IsVisible) Demo();
    }
    IntPtr Messages(IntPtr hwnd,int msg,IntPtr wp,IntPtr lp,ref bool handled){
        if(msg==0xFE){
            int old=HoldKey;
            Reset();pad.Scan();Text("Device").Text=pad.Description;Refresh();UpdateKeyPicker();
            if(old!=HoldKey && page<0)Say("Hold "+HoldName+" to use the pad");
        }
        if(msg==0xFF){
            if(!window.IsVisible && Practice)return IntPtr.Zero;
            bool before=pad.FnDown;
            pad.Input(lp,Touch);
            if(before!=pad.FnDown){
                if(recordKey && pad.FnDown)ChooseKey(Settings.Fn);
                else Poll();
            }
        }
        return IntPtr.Zero;
    }
    void Touch(int kind,double x,double y){
        Poll();
        ProcessContact(kind,x,y);
    }
    void ProcessContact(int kind,double x,double y){
        lastInput=DateTime.UtcNow;
        bool wasDown=contact;
        contact=kind!=0;
        if(!held || !hookOK){ignore=contact;return;}
        if(kind<0 || ignore){
            stroke=null;ignore=contact;desktop.Reset(false);Refresh();return;
        }
        if(kind==0){
            var done=stroke;
            stroke=null;
            desktop.Reset(cfg.Block && done!=null && done.Captures && (done.Zone!="Draw" || done.Moved));
            Refresh();
            if(done==null)return;
            if(training!=null){Train(done);return;}
            Slot action=done.Finish();
            if(action!=null) Dispatch(action.Action,action.Name,done.Map);
            else if(done.Zone=="Draw" && done.Moved)Say("Shape not recognized");
            else if(done.Map.IsRow(done.Zone))Say("Selection canceled");
            else Say(Text("Feedback").Text);
            return;
        }
        if(!wasDown){
            stroke=new Stroke(active,x,y,training!=null);
            if(stroke.Zone=="None")stroke=null;
        }
        if(stroke==null)return;
        BindingAction step=stroke.Update(x,y);
        if(cfg.Block && (stroke.Captures || training!=null))desktop.Guard(stroke.Zone!="Draw" || stroke.Moved);
        Refresh();
        if(step!=null) Dispatch(step,"",active);
        else if(active.IsRow(stroke.Zone)){
            Say(stroke.Selected>=0?active.Items(stroke.Zone)[stroke.Selected].Name+"  /  lift to select":"Lift to cancel");
        }else if(!wasDown){
            Say(stroke.Zone=="Draw"?"Drawing…":stroke.Zone+" slider  /  "+(stroke.Captures?"slide to adjust":"off"));
        }else if(page<0 && training==null)overlay.Update(cfg.Overlay,active,stroke,Text("Feedback").Text);
    }
    async void Dispatch(BindingAction a,string title,Layout m){
        string label=title==""?a.ToString():title+"  /  "+a;
        if(Practice || a.Kind=="Unassigned"){Say(label);return;}
        if(busy)return;
        busy=true;
        try{
            string message=await desktop.Run(a,m);
            if(m==active || !held)Say(message);
        }catch(Exception err){Say(err.GetBaseException().Message);}
        finally {busy=false;}
    }
    void KeyPressed(object sender,KeyEventArgs e){
        if(!recordKey && e.Key==Key.Z && Keyboard.Modifiers==ModifierKeys.Control){
            var field=Keyboard.FocusedElement as TextBox;
            if(field!=null && field.IsUndoEnabled && field.CanUndo)return;
            e.Handled=true;Undo();return;
        }
        if(!recordKey)return;
        e.Handled=true;
        Key key=e.Key==Key.System?e.SystemKey:e.Key;
        int vk=KeyInterop.VirtualKeyFromKey(key);
        if(vk<=0 || e.IsRepeat)return;
        ChooseKey(key==Key.Escape?cfg.Key:vk);
    }
    void ChooseKey(int key){
        recordKey=false;
        if(cfg.Key!=key){cfg.Key=key;Save();}
        if(page>=0)Guide(page);else Edit();
    }
    Button keyPicker;
    TextBlock keyInfo;
    void UpdateKeyPicker(){
        if(keyPicker==null)return;
        keyPicker.Content=recordKey?"Press a key or Esc to cancel":HoldName;
        if(keyInfo==null)return;
        keyInfo.Text=cfg.Key!=Settings.Fn?"":pad.FnAvailable
            ?"Fn is available. Hold it while using the pad."
            :"Fn is not reported by this keyboard. Trackpad uses Right Ctrl instead.";
        keyInfo.Visibility=keyInfo.Text==""?Visibility.Collapsed:Visibility.Visible;
    }
    void PickKey(StackPanel host){
        var row=Row(host);
        keyPicker=AddButton(row,"",()=>{
            if(recordKey){ChooseKey(cfg.Key);return;}
            recordKey=true;
            CancelPlacement();Reset();UpdateKeyPicker();
            Text("Hint").Text="Press a key to select it. Esc cancels.";
        });
        if(cfg.Key!=Settings.Fn)AddButton(row,"Use Fn",()=>ChooseKey(Settings.Fn));
        keyPicker.ToolTip="Change hold key";
        keyInfo=page>=0?Note(host,""):null;
        UpdateKeyPicker();
    }
    Button AddButton(StackPanel host,string name,Action handler,bool primary=false){
        var b=new Button{Content=name};
        if(primary)b.Style=(Style)window.FindResource("Primary");
        if(handler!=null)b.Click+=(s,e)=>handler();
        host.Children.Add(b);return b;
    }
    TextBlock Note(StackPanel host,string text,bool bold=false){
        var n=new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,FontSize=bold?15:13,
            FontWeight=bold?FontWeights.SemiBold:FontWeights.Normal,Margin=new Thickness(0,8,0,6)};
        n.SetResourceReference(TextBlock.ForegroundProperty,bold?"Ink":"Muted");
        if(!bold)n.FontFamily=(FontFamily)window.FindResource("Body");
        host.Children.Add(n);return n;
    }
    void Demo(){
        var map=layout;
        double t=(DateTime.UtcNow-started).TotalSeconds;
        if(page==0 || page==4)t*=.72;
        double f=t%3/3;
        int mode=page==0?(int)(t/3)%3:page==1?0:page==2?1:page==3?2:3;
        if(mode==0 && !map.Left.IsVisible() && !map.Right.IsVisible()){
            view.Live=null;Say("Side edges are off  /  add a slider");
        }else if(mode==0){
            bool right=!map.Left.IsVisible() || (map.Right.IsVisible() && (int)(t/3)%2==0);
            double x=right?1-map.RightWidth*.005:map.LeftWidth*.005;
            view.Live=new Stroke(map,x,.81,false);view.Live.Update(x,.81-.55*(.5-.5*Math.Cos(f*2*Math.PI)));
            Say(right?"Right edge  /  Volume":"Left edge  /  Brightness");
            view.Message=(right?"Volume   ":"Brightness   ")+(int)(50-34*Math.Cos(f*2*Math.PI))+"%";
        }else if(mode==1 && map.TopHeight()==0){
            view.Live=null;Say("Top bar is off  /  add a button");
        }else if(mode==1){
            double y=map.Top*.005;
            view.Live=new Stroke(map,.02,y,false);view.Live.Update(.02+.96*Math.Min(1,f*1.28),y);
            Say(map.Buttons[view.Live.Selected].Name+"  /  "+map.Buttons[view.Live.Selected].Action);
        }else if(mode==2 && !map.CanDraw()){
            view.Live=null;Say("Drawing is off  /  add a shape");
        }else if(mode==2){
            view.Live=new Stroke(map,.63,.51,true);
            for(int i=0;i<=Math.Min(80,f*100);i++)view.Live.Update(.5+.13*Math.Cos(i*Math.PI/40),.51+.20*Math.Sin(i*Math.PI/40));
            Say(f>.8?"Circle  /  lift to finish":"Trace a single stroke");
        }else {view.Live=null;Say("Choose a key to practice");}
        view.InvalidateVisual();
    }
    void Guide(int step){
        keyPicker=null;keyInfo=null;
        layout=step<5?new Layout():cfg.MainLayout;
        recordKey=false;training=null;page=step;Reset();started=DateTime.UtcNow;
        Btn("Settings").Visibility=Btn("Guide").Visibility=Visibility.Collapsed;
        Panel("Intro").Visibility=Visibility.Visible;
        Panel("Tools").Visibility=Visibility.Collapsed;
        Find<Grid>("SettingsPanel").Visibility=Visibility.Collapsed;
        view.Highlight="";view.Selected=-1;view.Cursor=Cursors.Arrow;
        string[] titles={"Hold a key.\nSlide, tap, or draw.","Slide along an edge.","Slide to choose. Lift to run.","Draw your own shortcuts.","Choose a hold key.","Try it for yourself.","Make it yours."};
        string[] descriptions={
            "Hold one key to bring up your controls. Release it to go back to pointing. This tour lets you try the gestures before they can run anything.",
            "Start with one finger near the left edge for brightness or the right for volume. Slide up or down. The bottom starts off.\n\nSelect a slider to change its actions. Drag the centered handle to resize it.",
            "Slide across the top bar and lift on a button to choose it. Slide below the bar to cancel.\n\nDrag buttons onto a side to add them. Select a button to change its label and action.",
            "Draw in the middle and lift. Circle starts unassigned. Drag a shape to the middle and trace it three times to teach it.\n\nOnly the examples you teach are saved on this PC.",
            "Trackpad prefers Fn. You can pick a different hold key here or in Settings. Regular keys still reach the focused app.",
            "Hold your key before touching the pad. Try the right edge, the top row and a circle. Watch the dot and the result on the left.\n\nActions are off. During a gesture, the pointer and accidental taps are blocked. A connected mouse can pause too.",
            "Select any control to edit or disable it. Drag tools onto the pad to add more.\n\nEnable activates assigned actions. You can also customize in practice mode first."
        };
        Text("Step").Text="Guide   0"+(step+1)+" / 07";
        Text("Headline").Text=titles[step];Text("Copy").Text=descriptions[step];
        Text("Hint").Text=step<5?"Animated preview  /  no actions will run":"Practice mode  /  release your key to stop";
        Say("Hold "+HoldName+" to begin");
        var extra=Panel("Extras");extra.Children.Clear();
        Left.Children.Clear();Right.Children.Clear();
        if(step==4)PickKey(extra);
        if(step>0)AddButton(Left,"Back",()=>Guide(step-1));
        if(step!=6) AddButton(Right,"Customize first",()=>FinishGuide(false));
        if(step<6)AddButton(Right,step==0?"Start tour":step==4?"Practice":"Next",()=>Guide(step+1),true);
        else{
            AddButton(Right,"Customize first",()=>FinishGuide(false));
            AddButton(Right,"Enable",()=>FinishGuide(true),true);
        }
    }
    void FinishGuide(bool enable){
        layout=cfg.MainLayout;cfg.Guided=true;cfg.Enabled=enable;Save();
        index=0;Edit();
    }
}
