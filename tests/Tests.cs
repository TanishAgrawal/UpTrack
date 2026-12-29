using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Interop;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

class Tests {
    sealed class TestSettings : Settings {
        public override void Save(){} // UI checks must never modify the user's settings.
    }
    static void CheckSizes(){
        var s=Settings.Parse(@"{""Layouts"":[{""Side"":21,""Top"":24,""Buttons"":[{""Name"":""A"",""Height"":9},{""Name"":""B"",""Height"":30}]}]}");
        var m=s.Layouts[0];
        Check(m.LeftWidth==21 && m.RightWidth==21 && m.TopHeight()==24 && m.Buttons[1].Width==50,"Legacy profile uses shared top height");
        m.LeftWidth=7;m.RightWidth=25;m.Bottom=28;m.Lower.Visible=true;
        m.ResizeButton(0,36,new double[]{50,50});
        var saved=Settings.Parse(new JavaScriptSerializer().Serialize(s)).Layouts[0];
        Check(saved.LeftWidth==7 && saved.RightWidth==25 && saved.TopHeight()==24 && saved.Buttons[1].Width==64,"Save and reload asymmetric widths");
        Check(m.Zone(.069,.32)=="Left" && m.Zone(.07,.32)=="Draw" && m.Zone(.75,.8)=="Bottom" && m.Zone(.751,.8)=="Right","Asymmetric edge and corner boundaries");
        Check(m.Zone(.01,.239)=="Top" && m.Zone(.01,.24)=="Left" && m.Zone(.9,.239)=="Top" && m.Zone(.9,.24)=="Right","One shared top boundary across both sides");
        var slide=new Stroke(m,.359,.08,false);
        Check(slide.Selected==0 && slide.Update(.36,.21)==null && slide.Finish().Name=="B","Exact resized divider selects next button");
        slide.Update(.35,.24);
        Check(slide.Finish()==null,"Cancel on sliding below bar");
        slide.Update(1,.23);
        Check(slide.Finish().Name=="B","Re-enter bar at far right");
        m.Buttons.Reverse();
        Check(m.ButtonAt(.6,.23)==0 && m.Buttons[0].Name=="B","Button width follows reordering");
        m.Top=13;m.EqualWidths();
        Check(m.ButtonAt(.5,.12)==1 && m.ButtonAt(.1,.13)==-1 && saved.TopHeight()==24,"Shared height changes stay in current layout");
        m.ShowTop=false;m.Left.Visible=false;
        Check(m.Zone(0,0)=="Draw" && m.Zone(1,0)=="Right" && m.Zone(0,1)=="Bottom","Hidden edges yield space to adjacent active zones");
        m.Lower.Visible=false;m.Right.Visible=false;
        Check(m.Zone(1,1)=="Draw" && m.Zone(.5,0)=="Draw","Full-pad drawing");
        m.ShowShapes=false;
        var off=new Stroke(m,1,0,false);
        Check(!off.Captures && off.Update(0,1)==null && off.Finish()==null && off.Zone=="None","All areas off leaves normal pointer movement");
        saved=Settings.Parse(new JavaScriptSerializer().Serialize(s)).Layouts[0];
        Check(!saved.CanDraw() && saved.TopHeight()==0 && !saved.Left.IsVisible() && !saved.Right.IsVisible() && !saved.Lower.IsVisible(),"All hidden states survive reload");
        saved.Left.Visible=true;saved.ShowTop=true;
        Check(saved.Left.Plus.Kind=="Brightness up" && saved.LeftWidth==7 && saved.ButtonAt(.2,.12)==0 && saved.Buttons[0].Name=="B","Restored zones keep settings and actions");
        m.Buttons.Clear();m.ShowTop=true;m.FitWidths();
        saved=Settings.Parse(new JavaScriptSerializer().Serialize(s)).Layouts[0];
        Check(saved.TopHeight()==0 && saved.ButtonAt(.5,0)==-1 && saved.Buttons.Count==0,"Removing last button leaves a valid empty row on reload");
        var old=Settings.Parse(@"{""Layouts"":[{""Lower"":{""Plus"":{""Kind"":""Seek forward""}}},{""Lower"":{}}]}");
        Check(old.Layouts[0].Lower.IsVisible() && !old.Layouts[1].Lower.IsVisible(),"Upgrade preserves assigned bottom edge and hides unused bottom edge");
        m=new Layout();
        for(int count=1;count<=10;count++){
            m.Buttons=Enumerable.Range(0,count).Select(i=>new Slot("Test")).ToList();
            m.EqualWidths();
            for(int i=0;i<count;i++){
                var initial=m.Buttons.Select(b=>b.Width).ToArray();
                foreach(int width in new[]{1,5,15,41,99,100}){
                    m.ResizeButton(i,width,initial);
                    if(m.Buttons.Any(b=>b.Width<Layout.MinWidth) || Math.Abs(m.Buttons.Sum(b=>b.Width)-100)>1e-7 ||
                        m.ButtonAt(1,0)!=count-1 || m.ButtonAt(m.Boundary(i),0)!=i)throw new Exception("Invalid button geometry");
                }
                m.ResizeButton(i,initial[i],initial);
                if(!initial.SequenceEqual(m.Buttons.Select(b=>b.Width)))throw new Exception("Slider reversal changed widths");
            }
        }
        Check(true,"Width limits, full coverage and reversible resizing with 1–10 buttons");
        m.ResizeButton(9,55,m.Buttons.Select(b=>b.Width).ToArray());
        m.Buttons.RemoveAt(9);m.FitWidths();
        Check(m.Buttons.All(b=>Math.Abs(b.Width-100.0/9)<1e-7),"Removing the widest button redistributes all free space");
    }
    static void CheckCoverage(){
        for(int mask=0;mask<64;mask++){
            var m=new Layout();
            m.ShowShapes=(mask&16)!=0;
            m.Center.Visible=(mask&32)!=0;
            m.ShowTop=(mask&1)!=0;
            m.Left.Visible=(mask&2)!=0;
            m.Right.Visible=(mask&4)!=0;
            m.Lower.Visible=(mask&8)!=0;
            m.PrepareSizes();
            foreach(string side in new[]{"Bottom","Top","Right","Left","Center","Bottom","Top"}){
                if(!m.Active(side))continue;
                foreach(int size in new[]{100,1,43,100}){
                    m.Resize(side,size);
                    if(m.StartX()>m.EndX() || m.TopHeight()>m.EndY())throw new Exception("Overlapping sections");
                    if(m.CanDraw() && (m.EndX()-m.StartX()<24 || m.Bounds("Draw").Height<.23999))throw new Exception("Center lost");
                    foreach(string zone in Layout.Sections.Where(m.Active)){
                        Rect r=m.Bounds(zone);
                        if(r.Width<=0 || r.Height<=0 || m.Zone(r.X+r.Width/2,r.Y+r.Height/2)!=zone)
                            throw new Exception("Unreachable "+zone);
                    }
                }
            }
        }
        Check(true,"Resizing preserves reachable controls and avoids overlap for all 64 visibility combinations");
    }
    static int passed;
    public static void Check(bool ok,string name){
        if(!ok)throw new Exception("Failed: "+name);
        Console.WriteLine("OK  "+name);passed++;
    }
    [STAThread] static int Main(){
        try {
            var pad=new Touchpad();
            pad.Scan();
            Console.WriteLine(pad.Description);
            using(var source=new HwndSource(new HwndSourceParameters("Input test"){WindowStyle=0,Width=1,Height=1})){
                pad.Register(source.Handle);Check(true,"Raw Input registration");
                pad.TestReports();
                pad.TestFunctionShift();
            }
            Layout m=new Layout();
            CheckSizes();CheckCoverage();
            string folder=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString());
            Directory.CreateDirectory(folder);
            string old=Path.Combine(folder,"previous.json"),current=Path.Combine(folder,"UpTrack","settings.json");
            try{
                File.WriteAllText(old,new JavaScriptSerializer().Serialize(new Settings{Guided=true}));
                Check(Settings.LoadFrom(current,old).Guided && File.Exists(old) && File.Exists(current),"Import legacy preferences without deleting them");
                File.WriteAllText(old,"{}");
                Check(Settings.LoadFrom(current,old).Guided,"Use existing UpTrack preferences first");
            }finally{
                File.Delete(old);File.Delete(current);
                if(Directory.Exists(Path.GetDirectoryName(current)))Directory.Delete(Path.GetDirectoryName(current));
                Directory.Delete(folder);
            }
            Check(Startup.Command(@"C:\My Apps\UpTrack.exe")=="\"C:\\My Apps\\UpTrack.exe\" --startup","Quote startup executable paths");
            Settings s=Settings.Copy(new Settings());
            Check(s.Key==Settings.Fn && !s.Enabled && !s.Guided && s.Block && s.Overlay=="Full map","First launch preferences");
            Check(s.EffectiveKey(true)==Settings.Fn && Desktop.KeyName(s.EffectiveKey(true))=="Fn","Fn selected on reporting keyboards");
            Check(s.EffectiveKey(false)==Settings.RightCtrl && Desktop.KeyName(s.EffectiveKey(false))=="Right Ctrl","Fallback to Right Ctrl when Fn is unavailable");
            Check(Settings.Parse(@"{""Key"":164}").Key==Settings.Fn && Settings.Parse(@"{""Key"":0}").Key==Settings.Fn,"Migrate previous Left Alt and unconfigured keys");
            Check(Settings.Parse(@"{""Key"":164,""KeyVersion"":1}").Key==164 && Settings.Parse(@"{""Key"":162}").Key==162,"Preserve other keys and explicitly reselected Alt");
            Check(s.Layouts[0].Buttons.Count==5 && s.Layouts[0].Shapes.Count==1,"Settings round trip");
            Check(m.Buttons[0].Action.Kind=="Unassigned" && m.Buttons[1].Action.Kind=="Unassigned" && m.Shapes[0].Action.Kind=="Unassigned","Notes, screenshot and circle unassigned");
            var b=new Stroke(m,0,0,false);
            Check(b.Update(.65,.1)==null && b.Finish().Name=="Play / pause","Slide to choose final button");
            b.Update(1,.1);Check(b.Finish().Name=="Mute","Rightmost coordinate");
            b.Update(.2,.4);Check(b.Finish()==null,"Cancel below strip");
            var r=new Stroke(m,.95,.6,false);
            Check(r.Update(.95,.58)==null,"Movement threshold");
            Check(r.Update(.95,.55).Kind=="Volume up" && r.Update(.95,.6).Kind=="Volume down","Volume in both directions");
            var l=new Stroke(m,.03,.6,false);
            Check(l.Update(.5,.7).Kind=="Brightness down" && l.Update(.03,.65).Kind=="Brightness up","Locked starting zone");
            Check(m.Zone(.25,.95)=="Draw","Unused bottom is hidden by default");
            m.Lower=new Edge("Seek forward","Seek back",3);
            var bot=new Stroke(m,.25,.95,false);
            Check(bot.Update(.85,.95).Kind=="Seek forward" && bot.Update(.65,.95).Kind=="Seek back","Optional media seeking");
            var circle=new Stroke(m,.5,.3,false);
            for(int i=0;i<=90;i++)circle.Update(.5-.14*Math.Sin(i*Math.PI/45),.5-.2*Math.Cos(i*Math.PI/45));
            Check(circle.Finish()!=null && circle.Finish().Name=="Circle","Variable aspect and direction circle");
            var tick=new Stroke(m,.3,.48,false);tick.Update(.45,.65);tick.Update(.68,.31);
            Check(tick.Finish()==null,"Unknown drawing");
            var trained=new Slot("Tick","Task View");
            trained.Examples.Add(Recognizer.Sample(tick.Path));m.Shapes.Add(trained);
            Check(Recognizer.Match(Settings.Copy(m),tick.Path).Name=="Tick","Custom shape survives serialization");
            Check(new Stroke(m,.6,.6,false).Finish()==null,"Stationary center tap");
            Desktop.Validate(new BindingAction("Shortcut"){Value="Ctrl+Shift+T"});
            Check(true,"Custom shortcut parser");
            bool rejected=false;
            try{Desktop.Validate(new BindingAction("Open website"){Value="file:///C:/test"});}catch(ArgumentException){rejected=true;}
            Check(rejected,"Reject non-web protocols");
            var app=App.CreateApplication();
            var background=new App(new TestSettings{Guided=true,Enabled=true,Overlay="Off",Block=false});
            background.TestTray();
            var slider=new Stroke(new Layout(),.95,.8,false);
            var drawing=new Stroke(new Layout(),.5,.5,true);
            for(int i=0;i<3000;i++){
                double y=.2+.6*(i%100)/100;
                slider.Update(.95,y);drawing.Update(.5,y);
            }
            Check(slider.Path.Count==2 && slider.Moved && slider.Path[0].Y==.8,"Sliders retain only start and latest contact");
            Check(drawing.Path.Count==1500 && drawing.Path[0].Y==.5,"Long drawings retain a bounded recognition trace");
            var controller=new App(new TestSettings());
            controller.TestUi();
            try{Console.WriteLine("Audio readback "+Media.Audio(0));}catch(Exception e){Console.WriteLine("Audio unavailable: "+e.Message);}
            try{Console.WriteLine("Brightness readback "+Media.Brightness(0));}catch(Exception e){Console.WriteLine("Brightness unavailable: "+e.Message);}
            try{System.Threading.Tasks.Task.Run(()=>Media.Connect()).GetAwaiter().GetResult();Console.WriteLine("Media session API connected");}catch(Exception e){Console.WriteLine("Media session unavailable: "+e);}
            Console.WriteLine(passed+" checks passed.");
            app.Shutdown();
            return 0;
        }catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
}

internal sealed partial class Touchpad {
    [DllImport("hid.dll")] static extern int HidP_SetUsageValue(int type,ushort page,ushort link,ushort usage,uint value,byte[] prep,byte[] report,uint length);
    [DllImport("hid.dll")] static extern int HidP_SetUsages(int type,ushort page,ushort link,ushort[] usages,ref uint count,byte[] prep,byte[] report,uint length);
    public void TestFunctionShift(){
        Console.WriteLine("System Control registration: "+fnRegistered+" / Fn inputs: "+fnSources.Count);
        Tests.Check(HasFunctionShift(new ushort[]{0x97},1) && !HasFunctionShift(new ushort[]{0x98,0x99,0x97},2)
            && !HasFunctionShift(new ushort[]{0x97},0),"Fn press distinguished from Fn Lock and release");
        foreach(var source in fnSources.Values){
            source.Report[0]=source.Field.Report;
            if(source.IsValue)HidP_SetUsageValue(0,DesktopPage,source.Field.Link,FunctionShift,1,source.Data,source.Report,(uint)source.Report.Length);
            else {
                uint count=1;
                HidP_SetUsages(0,DesktopPage,source.Field.Link,new[]{FunctionShift},ref count,source.Data,source.Report,(uint)source.Report.Length);
            }
            source.Read();
            Tests.Check(source.Pressed,"Synthetic Fn press on detected device");
            Array.Clear(source.Report,0,source.Report.Length);
            source.Report[0]=source.Field.Report;source.Read();
            Tests.Check(!source.Pressed,"Synthetic Fn release on detected device");
        }
    }
    public void TestReports(){
        foreach(var p in pads.Values){
            uint len=(uint)p.Report.Length;
            p.Report[0]=p.X.Report;
            uint n=2;
            HidP_SetUsageValue(0,13,0,0x54,1,p.Data,p.Report,len);
            HidP_SetUsageValue(0,1,p.X.Link,0x30,(uint)p.X.Max/2,p.Data,p.Report,len);
            HidP_SetUsageValue(0,1,p.Y.Link,0x31,(uint)p.Y.Max/2,p.Data,p.Report,len);
            HidP_SetUsages(0,13,p.X.Link,new ushort[]{0x42,0x47},ref n,p.Data,p.Report,len);
            int kind=99;double left=0,top=0;
            Action<int,double,double> read=(k,x,y)=>{kind=k;left=x;top=y;};
            p.Parse(read);
            Tests.Check(kind==1 && Math.Abs(left-.5)<.01 && Math.Abs(top-.5)<.01,"Synthetic touch using hardware descriptor");
            HidP_SetUsageValue(0,13,0,0x54,2,p.Data,p.Report,len);p.Parse(read);
            Tests.Check(kind<0,"Multiple contacts cancel");
            Array.Clear(p.Report,0,p.Report.Length);p.Report[0]=p.X.Report;
            HidP_SetUsageValue(0,13,0,0x54,1,p.Data,p.Report,len);p.Parse(read);
            Tests.Check(kind==0,"Finger lift report");
        }
    }
}
internal sealed partial class MapView {
    public void TestDrag(bool button,double percent){
        Rect r=button?buttonGrip:sectionGrip;
        Point p=new Point(r.X+r.Width/2+7,r.Y+r.Height/2+7);
        GripType grip=GripAt(p);
        if(grip!=(button?GripType.Button:GripType.Section))throw new Exception("Missing resize handle on "+Highlight);
        if(!button){
            Rect bounds=Pixels(Map.Bounds(Highlight),ActualWidth-14,ActualHeight-14);
            double offset=Across(grip)?p.Y-7-bounds.Y-bounds.Height/2:p.X-7-bounds.X-bounds.Width/2;
            if(Math.Abs(offset)>1e-7)throw new Exception("Off-center section grip");
        }
        StartResize(grip,p);
        if(Across(grip))p.X+=(ActualWidth-14)*percent/100;
        else p.Y+=(ActualHeight-14)*percent/100;
        DragTo(p);EndResize();
    }
}
internal partial class App {
    public void TestTray(){
        Tests.Check(window==null && view==null && overlay==null,"Tray starts without editor or overlay");
        var input=new InputSink(this);
        try{
            pad.Register(input.Handle);
            Messages(0xFE,IntPtr.Zero);
            Tests.Check(input.Handle!=IntPtr.Zero && window==null,"Raw input registration and device changes before opening settings");
        }finally{input.DestroyHandle();}
        held=hookOK=true;active=layout;
        ProcessContact(1,.01,.08);ProcessContact(0,0,0);
        Tests.Check(feedback.Contains("Unassigned") && window==null && overlay==null,"Tray handles an unassigned button without UI");
        Pause();
        Tests.Check(!held && !cfg.Enabled && window==null && !desktop.Freeze,"Pause before opening settings releases capture");
        EnsureEditor();
        var original=window;
        EnsureEditor();
        Tests.Check(window==original && view!=null && !cfg.Enabled,"Create editor once, preserving pause");
        window.Close();
    }
    public void TestUi(){
        EnsureEditor();
        var content=(FrameworkElement)window.Content;
        Action<string> render=name=>{
            content.Measure(new Size(986,646));content.Arrange(new Rect(0,0,986,646));content.UpdateLayout();
            var bmp=new RenderTargetBitmap(986,646,96,96,PixelFormats.Pbgra32);
            bmp.Render(content);
            if(name!=null && Environment.GetEnvironmentVariable("UPTRACK_RENDER")=="1"){
                var encoder=new PngBitmapEncoder();encoder.Frames.Add(BitmapFrame.Create(bmp));
                using(var file=File.Create("bin/"+name+".png"))encoder.Save(file);
            }
        };
        for(int i=0;i<=6;i++){
            Guide(i);
            if(i<5)Demo();
            render("Guide"+i);
            Tests.Check(Panel("Intro").ActualHeight<=500,"Walkthrough page "+(i+1));
        }
        Tests.Check(Panel("Tools").Visibility==Visibility.Collapsed,"Tour hides editor tools");
        var legacy=new Layout{Process="legacy",LeftWidth=25};
        legacy.Buttons[0].Name="Old shortcut";
        cfg.Layouts.Add(legacy);
        Edit();render("Settings0");
        Tests.Check(Editor.Children.OfType<CheckBox>().Any(c=>(string)c.Content=="Start with Windows"),"Startup option in settings");
        Tests.Check(Text("KeyLabel").Text=="Right Ctrl" && keyPicker.Content.ToString()=="Right Ctrl" && keyInfo==null,
            "Map and settings both show the active fallback");
        keyPicker.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Tests.Check(recordKey && keyPicker.Content.ToString()=="Listening…","Hold key picker shows listening state");
        using(var source=new HwndSource(new HwndSourceParameters("Key picker test"){WindowStyle=0})){
            Action<System.Windows.Input.Key> pressKey=key=>{
                var args=new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice,source,0,key);
                args.RoutedEvent=System.Windows.Input.Keyboard.PreviewKeyDownEvent;
                window.RaiseEvent(args);
                Tests.Check(args.Handled && !recordKey,"Picker consumes "+key+" and stops listening");
            };
            pressKey(System.Windows.Input.Key.LeftAlt);
            Tests.Check(((StackPanel)keyPicker.Parent).Children.Count==1,"Only one hold key control after reassignment");
            keyPicker.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            pressKey(System.Windows.Input.Key.Escape);
        }
        Tests.Check(Text("KeyLabel").Text=="LeftAlt" && keyPicker.Content.ToString()=="LeftAlt" && keyInfo==null,"Manual hold key selection");
        Undo();
        Tests.Check(cfg.Key==Settings.Fn && Text("KeyLabel").Text=="Right Ctrl","Undo restores Fn preference and active fallback");
        Tests.Check(window.FindName("Profiles")==null && window.FindName("AddApp")==null && window.FindName("RemoveApp")==null,
            "Editor has no app selector or profile buttons");
        Tests.Check(layout==cfg.MainLayout && view.Map==layout && Text("MapLabel").Text=="PRACTICE",
            "Practice uses the default layout with no app label");
        view.Pick("Left",-1);
        Btn("Settings").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Tests.Check(selection=="" && Btn("Settings").Visibility==Visibility.Visible,"Settings remain accessible from title bar");
        Tests.Check(Panel("Tools").Children.Count==3 && Btn("ButtonTool").TranslatePoint(new Point(),view).Y>view.ActualHeight,
            "Three tools are below the map");
        foreach(var button in Panel("Tools").Children.OfType<Button>()){
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            PreviewAt(new Point(60,30));PlaceSample();
            Tests.Check(tool==null && view.Preview==null && layout.Buttons.Count==5,button.Name+" ignores click and hover");
        }
        view.Pick("Top",0);render("Settings1");
        double gap=Text("Feedback").TranslatePoint(new Point(),Btn("ButtonTool")).Y-Btn("ButtonTool").ActualHeight;
        Tests.Check(gap>=14 && Text("Hint").TranslatePoint(new Point(),Panel("Tools")).Y+Text("Hint").ActualHeight<=Panel("Tools").ActualHeight+74,
            "Editor feedback clears the tools and fits two lines of help");
        int edits=history.Count;
        Btn("Theme").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        render("LightEditor");
        Tests.Check(cfg.LightTheme && Settings.Parse(new JavaScriptSerializer().Serialize(cfg)).LightTheme &&
            ((SolidColorBrush)Text("Feedback").Foreground).Color.R<80 && selection=="Top","Light theme persists and preserves selection");
        Btn("Theme").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        render(null);
        Tests.Check(!cfg.LightTheme && history.Count==edits && ((SolidColorBrush)Text("Feedback").Foreground).Color.R>180,
            "Dark theme restored without changing edit history");
        Tests.Check(advanced.Visibility==Visibility.Collapsed,"No empty advanced section for ordinary buttons");
        Tests.Check(!Editor.Children.OfType<StackPanel>().SelectMany(row=>row.Children.OfType<Button>()).Any(b=>b.Content.ToString().StartsWith("Move ")),"No directional move buttons");
        BeginToolDrag("Button",true);PreviewAt(new Point(view.ActualWidth*.7,30));
        Tests.Check(view.Preview.Buttons[3].Name=="Notes" && layout.Buttons[0].Name=="Notes","Reordering previews without modifying the original");
        PlaceSample();
        Tests.Check(index==3 && layout.Buttons[3].Name=="Notes","Drag moves a button within a row");
        var saved=Settings.Parse(new JavaScriptSerializer().Serialize(cfg));
        Tests.Check(saved.MainLayout.Buttons[3].Name=="Notes" && saved.Layouts.Count==2 &&
            saved.Layouts[1].Process=="legacy" && saved.Layouts[1].Buttons[0].Name=="Old shortcut" && saved.Layouts[1].LeftWidth==25,
            "Edits save to the shared layout and preserve old application settings");
        BeginToolDrag("Button",true);PreviewAt(new Point(20,155));PlaceSample();
        Tests.Check(layout.Buttons[3].Name=="Notes" && !layout.IsRow("Left"),"Reorder cannot displace a slider");
        BeginToolDrag("Button",true);PreviewAt(new Point(30,30));PlaceSample();
        Editor.Children.OfType<StackPanel>().SelectMany(row=>row.Children.OfType<Button>())
            .Single(button=>(string)button.Content=="Disable row").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Tests.Check(layout.TopHeight()==0 && layout.Buttons.Count==5,"Disable full row without losing assignments");
        BeginToolDrag("Slider");PreviewAt(new Point(200,12));PlaceSample();
        Tests.Check(layout.Upper.IsVisible() && !layout.IsRow("Top"),"A slider replaces a disabled row");
        Undo();Btn("Undo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Tests.Check(layout.IsRow("Top") && layout.ButtonAt(.22,.12)==1,"Restore disabled group in one step");
        view.Pick("Right",-1);render("Settings2");
        Tests.Check(!advanced.IsExpanded && advanced.Visibility==Visibility.Visible && ((StackPanel)advanced.Content).Children.Contains(stepOptions),
            "Step settings default to collapsed");
        advanced.IsExpanded=true;render("Advanced");
        Tests.Check(((StackPanel)advanced.Content).Children.OfType<StackPanel>().Any(r=>r.Children.OfType<TextBlock>().Any(b=>b.Text=="Travel per step")),
            "Slider travel is inside Advanced");
        view.Pick("Top",1);
        Editor.Children.OfType<ComboBox>().Last().SelectedItem="Seek forward";
        Tests.Check(!advanced.IsExpanded && advanced.Visibility==Visibility.Visible,"Button seek steps appear inside collapsed Advanced");
        Editor.Children.OfType<ComboBox>().Last().SelectedItem="Unassigned";
        Tests.Check(advanced.Visibility==Visibility.Collapsed,"Changing action hides unused step settings");
        view.Pick("Draw",-1);render("Settings3");
        Tests.Check(true,"Rendered settings and each contextual editor");
        page=5;active=layout;held=hookOK=true;
        ProcessContact(1,.25,.1);ProcessContact(1,.95,.1);ProcessContact(0,0,0);
        Tests.Check(Text("Feedback").Text.Contains("Mute") && !cfg.Enabled,"Safe practice lift");
        ProcessContact(1,.25,.1);ProcessContact(-1,0,0);ProcessContact(1,.95,.1);ProcessContact(0,0,0);
        Tests.Check(stroke==null && !Text("Feedback").Text.Contains("Mute"),"Second finger disarms gesture");
        ProcessContact(1,.95,.1);Reset();ProcessContact(0,0,0);
        Tests.Check(stroke==null && !desktop.BlockClicks && !desktop.Freeze,"Key release clears input capture");

        Action disable=()=>Editor.Children.OfType<StackPanel>().SelectMany(row=>row.Children.OfType<Button>())
            .Single(button=>(string)button.Content=="Disable").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Action<string,double,double> hover=(kind,x,y)=>{
            BeginToolDrag(kind);PreviewAt(new Point(7+x*(view.ActualWidth-14),7+y*(view.ActualHeight-14)));
        };
        Edit("Top",0);render(null);
        var label=Editor.Children.OfType<TextBox>().Single();
        Tests.Check(OutsideEditor(Text("Feedback")) && !OutsideEditor(label) && !OutsideEditor(view) && !OutsideEditor(Btn("Undo")),
            "Background returns to menu while the editor, layout and buttons stay interactive");
        Action<UIElement> press=element=>element.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(
            System.Windows.Input.Mouse.PrimaryDevice,0,System.Windows.Input.MouseButton.Left){
            RoutedEvent=System.Windows.Input.Mouse.PreviewMouseDownEvent});
        press(label);
        Tests.Check(selection=="Top","Settings clicks preserve the selected button");
        press(Text("Feedback"));
        Tests.Check(selection=="","A click beneath the pad returns to main settings");
        Edit("Top",0);render(null);
        label=Editor.Children.OfType<TextBox>().Single();
        int count=history.Count;
        label.Text="A";label.Text="ABC";label.Text="ABC renamed";
        Tests.Check(history.Count==count+1 && layout.Buttons[0].Name=="ABC renamed","One undo step for a label edit");
        Undo();
        Tests.Check(layout.Buttons[0].Name=="Notes","Undo restores a label");
        Edit();render(null);
        Tests.Check(!Editor.Children.OfType<Expander>().Any(),"No disabled controls list");
        Editor.Children.OfType<ComboBox>().First().SelectedItem="Compact";
        Undo();
        Tests.Check(cfg.Overlay=="Full map","Undo works from main settings");

        hover("Button",.5,.5);PlaceSample();render(null);
        Tests.Check(selection=="Center" && layout.Zone(.5,.40)=="Center" && layout.Zone(.5,.82)=="Draw",
            "Center button and shape canvas share the middle");
        hover("Button",.69,.42);PlaceSample();render("CenterButtons");
        var centered=new Stroke(layout,.3,.42,false);
        centered.Update(.68,.44);
        Tests.Check(centered.Finish()==layout.Center.Items[1],"Slide and lift on a center button");
        view.TestDrag(true,-12);render(null);
        Tests.Check(layout.Center.Items[1].Width>60,"Center divider borrows from adjacent buttons");
        Undo();render(null);
        Tests.Check(layout.Center.Items[1].Width==50,"Undo restores the entire row");
        view.TestDrag(false,-9);
        Tests.Check(layout.CenterShare<50 && layout.Zone(.5,.72)=="Draw","Center height adjusts the remaining canvas");
        Undo();Undo();Undo();
        Tests.Check(!layout.Active("Center") && layout.CanDraw(),"Undo multiple center placements");
        hover("Slider",.5,.5);PlaceSample();render(null);
        Editor.Children.OfType<ComboBox>().First().SelectedItem="Volume up";
        var centerSlide=new Stroke(layout,.32,.4,false);
        Tests.Check(centerSlide.Update(.48,.4).Kind=="Volume up","Horizontal center slider runs its assigned action");
        var stored=Settings.Parse(new JavaScriptSerializer().Serialize(cfg)).MainLayout;
        Tests.Check(stored.Center.IsVisible() && stored.CanDraw() && stored.Zone(.5,.4)=="Center","Center survives save and reload");
        hover("Button",.45,.45);PlaceSample();
        Tests.Check(!layout.IsRow("Center") && Text("Hint").Text.Contains("slider"),"Center slider and buttons stay exclusive");
        Undo();Undo();
        Edit("Left");render(null);view.TestDrag(false,-4);
        view.Pick("Right",-1);render(null);view.TestDrag(false,-9);
        Tests.Check(layout.LeftWidth==8 && layout.RightWidth==21,"Drag sides independently");
        Tests.Check(stepOptions.Children.Count==1,"Volume only shows its own step setting");
        Editor.Children.OfType<ComboBox>().First().SelectedItem="Seek forward";
        Tests.Check(stepOptions.Children.Count==3,"Seek action reveals skip interval and explanation");
        Editor.Children.OfType<ComboBox>().First().SelectedItem="Volume up";
        hover("Button",.38,.05);render("InsertPreview");
        Tests.Check(view.Preview.Buttons.Count==6 && view.PreviewIndex==2 && layout.Buttons.Count==5,"Button snaps to the nearest insertion point");
        CancelPlacement();
        Tests.Check(layout.Buttons.Count==5 && view.Preview==null,"Cancel discards preview");
        hover("Slider",.5,.97);render("SliderPreview");
        Tests.Check(!layout.Active("Bottom") && view.Preview.Active("Bottom"),"Hover previews without changing settings");
        PlaceSample();render(null);view.TestDrag(false,-6);
        Tests.Check(layout.Bottom==20 && selection=="Bottom","Drop and resize a bottom slider");
        hover("Button",.5,.94);render("Conflict");PlaceSample();
        Tests.Check(!layout.IsRow("Bottom") && Text("Hint").Text.Contains("slider"),"Cannot mix buttons into a slider");
        disable();
        hover("Slider",.35,.08);PlaceSample();
        Tests.Check(!layout.Upper.IsVisible() && layout.Buttons.Count==5,"Cannot mix sliders into a button row");
        hover("Shape",.95,.5);PlaceSample();
        Tests.Check(layout.Shapes.Count==1 && Text("Hint").Text.Contains("middle"),"Shapes rejected on a side");
        hover("Shape",.55,.56);PlaceSample();render(null);
        Tests.Check(layout.Shapes.Count==2 && index==1 && selection=="Draw","Center shape added and selected");
        disable();view.Pick("Draw",-1);disable();
        Tests.Check(!layout.CanDraw() && layout.Zone(.5,.5)=="None","Disable shapes to free the center");
        view.Pick("Top",0);render(null);view.TestDrag(true,6);render(null);view.TestDrag(false,38);
        Tests.Check(Math.Abs(layout.Buttons[0].Width-25)<1e-7 && layout.Top==56 && layout.ButtonAt(1,.55)==4,"Button divider and one shared centered row handle");
        view.Pick("Top",0);render(null);view.TestDrag(true,24);
        Tests.Check(layout.Buttons[0].Width==50 && layout.Buttons.Skip(1).All(b=>b.Width>=12.5),
            "Five-button row snaps to half by sharing space across its neighbors");
        Undo();
        view.Pick("Top",3);render("CustomSizes");
        var action=Editor.Children.OfType<ComboBox>().Last();
        action.SelectedItem="Shortcut";
        Tests.Check(layout.Buttons[3].Action.Kind=="Play / pause","Pending target preserves saved action until Apply");
        view.Pick("Top",4);render(null);view.TestDrag(true,-85);render("ExtremeSizes");
        Tests.Check(layout.Buttons[0].Width==10 && layout.Buttons[4].Width==60,"Larger minimum button size");
        view.Pick("Left",-1);render(null);view.TestDrag(false,100);render("FullPad");
        Tests.Check(layout.StartX()==layout.EndX() && layout.Zone(.55,.8)=="Left","Sides can meet without a dead strip");
        view.Pick("Right",-1);render(null);
        view.TestDrag(false,-42);render(null);
        Tests.Check(layout.LeftWidth==50 && layout.RightWidth==50,"Right edge snaps to half when dragging from a filled split");
        view.TestDrag(false,-16);render("VolumeSplit");
        Tests.Check(layout.LeftWidth==33 && layout.RightWidth==67 && layout.Zone(.40,.8)=="Right",
            "Volume can expand past half by shrinking brightness");
        Undo();render(null);
        Tests.Check(layout.LeftWidth==50 && layout.RightWidth==50,"Undo a shared divider in one operation");
        hover("Button",.5,.5);PlaceSample();render(null);
        Tests.Check(layout.IsRow("Center") && layout.Zone(.5,.72)=="Center","Reopen the middle of a filled split");
        Undo();Undo();
        hover("Button",.5,.99);render("ButtonPreview");PlaceSample();
        Tests.Check(layout.IsRow("Bottom") && layout.Bounds("Bottom").Width>=.199,"Adding bottom row recovers space");
        hover("Button",layout.Bounds("Bottom").Right-.02,.99);PlaceSample();
        Tests.Check(layout.Lower.Items.Count==2,"Append bottom button");
        render(null);view.TestDrag(true,-3);
        Tests.Check(layout.Lower.Items.Last().Width>50 && layout.EndX()-layout.StartX()>20,
            "Packed button borrows space from adjacent sections");
        Undo();
        view.Pick("Right",-1);disable();
        hover("Button",.99,.7);PlaceSample();
        hover("Button",.99,.87);PlaceSample();render("VerticalButtons");
        Tests.Check(layout.Right.Items.Count==2 && layout.IsRow("Right"),"Vertical stack of buttons");
        var header=Editor.Children.OfType<StackPanel>().First();
        Tests.Check(header.Children.OfType<Button>().First().Content.ToString()=="Disable" &&
            header.TranslatePoint(new Point(),Editor).X==0,"Disable starts at the editor left edge");
        Tests.Check(header.Children.OfType<FrameworkElement>().Sum(c=>c.DesiredSize.Width)<=Editor.ActualWidth,"Column controls fit in the editor");
        var moved=layout.Right.Items[1].Name;
        BeginToolDrag("Button",true);
        PreviewAt(new Point(view.ActualWidth-20,7+(view.ActualHeight-14)*(layout.Bounds("Right").Top+.04)));
        PlaceSample();render(null);
        Tests.Check(index==0 && layout.Right.Items[0].Name==moved,"Vertical drag reorders within a column");
        BeginToolDrag("Button",true);
        PreviewAt(new Point(view.ActualWidth-20,view.ActualHeight-14));
        PlaceSample();render(null);
        view.TestDrag(true,-2);view.TestDrag(false,-3);
        var start=layout.Bounds("Right");
        var vertical=new Stroke(layout,.99,start.Top+.02,false);
        vertical.Update(.99,.99);
        Tests.Check(vertical.Finish()==layout.Right.Items.Last(),"Vertical button slide and lift");
        vertical.Update(.4,.99);
        Tests.Check(vertical.Finish()==null,"Exit to another row cancels selection");
        var previous=layout.Right.Items.Last();
        disable();
        Undo();
        Tests.Check(layout.Right.Items.Last().Name==previous.Name && !layout.Disabled.Any(d=>d.Zone=="Right"),"Restore disabled item to original side");
        var reloaded=Settings.Parse(new JavaScriptSerializer().Serialize(cfg)).Layouts[0];
        Tests.Check(reloaded.IsRow("Right") && reloaded.IsRow("Bottom") && !reloaded.CanDraw() && reloaded.Disabled.Count==0,"New controls survive reload without accumulating disabled items");
        foreach(string side in Layout.Sides)while(layout.Active(side)){Edit(side);disable();}
        render("AllOff");
        Tests.Check(!layout.HasAreas() && layout.Zone(.5,.02)=="None" && layout.Zone(.99,.8)=="None","Disable all controls via editor");
        hover("Slider",.5,.03);PlaceSample();render(null);view.TestDrag(false,100);
        layout.Upper.Plus=new BindingAction("Seek forward");
        var seek=new Stroke(layout,.1,.81,false);
        Tests.Check(layout.Top==100 && seek.Update(.3,.81).Kind=="Seek forward","Top slider can cover entire pad and responds horizontally");
        hover("Shape",.5,.5);PlaceSample();render(null);
        Tests.Check(layout.CanDraw() && layout.Top==76,"Restore center even when previously filled");
        layout=new Layout();
        layout.Buttons=Enumerable.Range(1,10).Select(i=>new Slot(i%2==0?"Screenshot":"Play / pause")).ToList();
        layout.Top=Layout.MinHeight;layout.EqualWidths();cfg.Layouts[0]=layout;
        Edit("Top",1);render("DenseRow");
        hover("Button",.5,.05);PlaceSample();
        Tests.Check(layout.Buttons.Count==10 && Text("Hint").Text.Contains("No room"),"Overfull top row rejected without data loss");
        Guide(2);Demo();render("CustomGuide");
        Tests.Check(view.Live.Selected>=0,"Guide uses safe demo layout after customization");
        window.Close();
    }
}
