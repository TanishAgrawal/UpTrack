using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

internal partial class App {
    string selection="";
    int index;
    StackPanel Editor{get{return Panel("Editor");}}
    StackPanel Row(StackPanel host){
        var r=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,6,0,4)};
        host.Children.Add(r);return r;
    }
    void Edit(string zone="",int selected=0){
        keyPicker=null;keyInfo=null;
        view.EndResize();
        CancelPlacement();
        page=-1;recordKey=false;training=null;Reset();
        selection=zone;index=selected;editGroup=null;
        Btn("Settings").Visibility=Btn("Guide").Visibility=Visibility.Visible;
        Panel("Intro").Visibility=Visibility.Collapsed;
        Find<Grid>("SettingsPanel").Visibility=Visibility.Visible;
        Panel("Tools").Visibility=Visibility.Visible;Panel("Tools").IsEnabled=true;
        Left.Children.Clear();Right.Children.Clear();Editor.Children.Clear();
        view.Cursor=Cursors.Hand;view.Highlight=zone;view.Selected=index;
        Text("Hint").Text="Drag a tool onto the pad or select a control to edit it.";
        Say(cfg.Enabled?"Hold "+HoldName+" to use the pad":"Practice mode");

        AddButton(Right,"Minimize to tray",()=>window.Hide());
        AddButton(Right,cfg.Enabled?"Pause":"Enable",()=>{
            cfg.Enabled=!cfg.Enabled;Save();Edit(selection,index);
        },true).IsEnabled=(registered || cfg.Enabled);
        if(zone=="")Setup();
        else if(zone=="Draw" || layout.IsRow(zone))SlotEditor(zone=="Draw");
        else SliderEditor();
        if(zone=="Center" && !layout.CanDraw() && !layout.Active("Bottom") && !layout.Active("Top"))
            Text("Hint").Text="The center fills the available space. Drag a tool to an edge to add a section.";
        Find<ScrollViewer>("Scroll").ScrollToTop();
        Refresh();
    }
    string ChooseExe(){
        var d=new OpenFileDialog{Filter="Windows application (*.exe)|*.exe",CheckFileExists=true};
        return d.ShowDialog(window)==true?d.FileName:null;
    }
    void Change(object group=null){Save(group);Refresh();}
    Slider Number(string label,double value,int min,int max,string unit,Action<int> set,StackPanel host=null){
        var row=Row(host??stepOptions);
        var name=Note(row,label);name.Width=150;name.Margin=new Thickness(0);
        var slider=new Slider{Minimum=min,Maximum=max,Value=value,TickFrequency=1,IsSnapToTickEnabled=true,Width=164,VerticalAlignment=VerticalAlignment.Center};
        System.Windows.Automation.AutomationProperties.SetName(slider,label);
        row.Children.Add(slider);
        var show=Note(row,"  "+value.ToString("0.#")+unit);show.Margin=new Thickness(0);show.FontFamily=(FontFamily)window.FindResource("Mono");
        slider.PreviewMouseLeftButtonDown+=(s,e)=>editGroup=null;
        slider.LostKeyboardFocus+=(s,e)=>editGroup=null;
        slider.ValueChanged+=(s,e)=>{int n=(int)Math.Round(slider.Value);show.Text="  "+n+unit;set(n);Change(slider);};
        return slider;
    }
    ComboBox Choice(StackPanel host,string[] opts,int selected,Action<int> changed){
        var c=new ComboBox{ItemsSource=opts,SelectedIndex=selected,HorizontalContentAlignment=HorizontalAlignment.Left};
        host.Children.Add(c);c.SelectionChanged+=(s,e)=>{if(c.SelectedIndex>=0)changed(c.SelectedIndex);};
        return c;
    }
    void ActionEditor(string title,BindingAction a){
        Note(Editor,title,true);
        var extra=new StackPanel();
        Action<string> show=kind=>{
            extra.Children.Clear();
            if(kind!="Shortcut" && kind!="Open app" && kind!="Open website")return;
            string hint=kind=="Shortcut"?"Example   Ctrl+Shift+T":kind=="Open app"?"Choose a Windows application":"Enter a full https:// address";
            Note(extra,hint);
            var row=Row(extra);
            var input=new TextBox{Width=kind=="Open app"?217:272,Text=a.Kind==kind?a.Value:""};
            row.Children.Add(input);
            if(kind=="Open app")AddButton(row,"…",()=>{var p=ChooseExe();if(p!=null)input.Text=p;});
            var save=AddButton(row,"Apply",()=>{
                var temp=new BindingAction(kind){Value=input.Text.Trim()};
                try{Desktop.Validate(temp);}
                catch(Exception er){Say(er.Message);return;}
                a.Kind=temp.Kind;a.Value=temp.Value;Change();UpdateSteps();Say("Saved  /  "+a);
            });
            save.Margin=new Thickness(6,0,0,0);
            Note(extra,"Click Apply to save this target.");
        };
        Choice(Editor,BindingAction.Options,Array.IndexOf(BindingAction.Options,a.Kind),i=>{
            string k=BindingAction.Options[i];
            if(k!="Open app" && k!="Open website" && k!="Shortcut"){
                a.Kind=k;a.Value="";Change();UpdateSteps();
            }
            show(k);
        });
        Editor.Children.Add(extra);show(a.Kind);
    }
    StackPanel stepOptions;
    Expander advanced;
    void AddAdvanced(Edge edge=null){
        var content=new StackPanel();
        stepOptions=new StackPanel();
        content.Children.Add(stepOptions);
        if(edge!=null){
            Number("Travel per step",edge.Distance,1,25,"%",v=>edge.Distance=v,content);
            Note(content,"Shorter travel triggers more steps for the same swipe.");
        }
        advanced=new Expander{Header="Advanced",Content=content,Margin=new Thickness(0,16,0,0)};
        advanced.SetResourceReference(Control.ForegroundProperty,"Secondary");
        Editor.Children.Add(advanced);
        UpdateSteps();
    }
    void Steps(params BindingAction[] actions){
        stepOptions.Children.Clear();
        if(actions.Any(a=>a.Kind.StartsWith("Volume ")))
            Number("Volume per step",layout.VolumeStep,1,15,"%",v=>layout.VolumeStep=v);
        if(actions.Any(a=>a.Kind.StartsWith("Brightness ")))
            Number("Brightness per step",layout.BrightnessStep,1,20,"%",v=>layout.BrightnessStep=v);
        if(actions.Any(a=>a.Kind.StartsWith("Seek "))){
            Number("Skip per step",layout.SeekSeconds,1,60," s",v=>layout.SeekSeconds=v);
            Note(stepOptions,"Each step skips this many seconds in a supported media player.");
        }
    }
    void UpdateSteps(){
        if(selection=="" || stepOptions==null)return;
        if(selection=="Draw" || layout.IsRow(selection))Steps(layout.Items(selection)[index].Action);
        else {
            var edge=layout.Slider(selection);
            Steps(edge.Plus,edge.Minus);
        }
        bool available=stepOptions.Children.Count>0 || (selection!="Draw" && !layout.IsRow(selection));
        if(!available)advanced.IsExpanded=false;
        advanced.Visibility=available?Visibility.Visible:Visibility.Collapsed;
    }
    void DisableButton(StackPanel row){
        string zone=selection;
        var button=AddButton(row,"Disable",()=>{
            layout.Disable(zone,index);
            Save();Edit();Say("Control disabled");
        });
        button.Style=(Style)window.FindResource("DisableAction");
        button.ToolTip="Free this space. Undo restores the control.";
    }
    void SliderEditor(){
        bool horizontal=Layout.Horizontal(selection);
        var edge=layout.Slider(selection);
        Note(Editor,selection+" slider",true).FontSize=20;
        var row=Row(Editor);
        DisableButton(row);
        Text("Hint").Text="Drag the center grip to resize. Nearby controls adjust automatically.";
        ActionEditor(horizontal?"Slide right":"Slide up",edge.Plus);
        ActionEditor(horizontal?"Slide left":"Slide down",edge.Minus);
        AddAdvanced(edge);
    }
    void SlotEditor(bool shape){
        var list=layout.Items(selection);
        var item=list[index];
        Note(Editor,shape?"Shape":selection+" button",true).FontSize=20;
        var row=Row(Editor);
        DisableButton(row);
        if(list.Count>1){
            string all=shape?"Disable all":Layout.Horizontal(selection)?"Disable row":"Disable column";
            var group=AddButton(row,all,()=>{
                layout.ShowGroup(selection,false);Save();Edit();Say("Group disabled");
            });

            group.Style=(Style)window.FindResource("DisableAction");
            group.ToolTip="Free this space. Undo restores the group.";
        }
        if(!shape && list.Count>1){
            AddButton(row,"Equal sizes",()=>{layout.EqualWidths(selection);Change();});
            foreach(var button in row.Children.OfType<Button>()){
                button.Padding=new Thickness(8,9,8,9);
                button.FontSize=13;
            }
        }
        if(shape && list.Count>1){
            Choice(Editor,list.Select(x=>x.Name).ToArray(),index,i=>Edit("Draw",i));
        }
        Note(Editor,"Label",true);
        var input=new TextBox{Text=item.Name,MaxLength=26,IsUndoEnabled=false};
        input.LostKeyboardFocus+=(s,e)=>editGroup=null;
        Editor.Children.Add(input);
        input.TextChanged+=(s,e)=>{
            if(String.IsNullOrWhiteSpace(input.Text))return;
            item.Name=input.Text.Trim();
            if(shape && list.Count>1){
                var selector=Editor.Children.OfType<ComboBox>().First();
                ((string[])selector.ItemsSource)[index]=item.Name;
                selector.Items.Refresh();
            }
            Change(input);
        };
        ActionEditor("Action on lift",item.Action);
        AddAdvanced();
        if(shape){
            Text("Hint").Text="Draw in the middle and lift to run the assigned action.";
            AddButton(Row(Editor),item.Examples.Count==0?"Teach shape":"Retrain shape",()=>BeginTraining(item),true);
            Number("Match tolerance",layout.Tolerance,4,30,"%",v=>layout.Tolerance=v,Editor);
            Note(Editor,"Higher tolerance accepts looser drawings.");
        }else Text("Hint").Text=list.Count>1?"Drag a button to reorder it or a divider to resize it.\nDrag the center grip to resize the section.":"Drag the center grip to resize. Nearby controls adjust automatically.";
    }
    void BeginTraining(Slot item){
        CancelPlacement();Panel("Tools").IsEnabled=false;Reset();training=item;samples.Clear();
        Editor.Children.Clear();Right.Children.Clear();Left.Children.Clear();
        Note(Editor,"Teach   /   "+item.Name,true);
        Note(Editor,"Hold "+HoldName+" and draw the same shape three times on the physical pad. Lift your finger between attempts. Use a similar starting point and direction.");
        AddButton(Row(Editor),"Cancel training",()=>Edit("Draw",index));
        Text("Hint").Text="Training  /  actions are off until you finish or cancel";
        Say("Draw example 1 of 3");
        Refresh();
    }
    void Train(Stroke done){
        var template=Recognizer.Sample(done.Path);
        if(template==null){Say("Try a larger shape");return;}
        samples.Add(template);
        if(samples.Count<3){Say("Draw example "+(samples.Count+1)+" of 3");return;}
        training.Examples=new System.Collections.Generic.List<double[]>(samples);
        string name=training.Name;training=null;
        Save();Edit("Draw",index);Say("Saved  /  "+name);
    }
    void Setup(){
        var title=Note(Editor,"Activation",true);
        title.FontSize=24;
        Note(Editor,"Hold key",true);
        PickKey(Editor);
        Note(Editor,"On-Screen Pop up",true).Margin=new Thickness(0,20,0,12);
        string[] modes={"Full map","Compact","Off"};
        Choice(Editor,modes,Array.IndexOf(modes,cfg.Overlay),i=>{cfg.Overlay=modes[i];Save();});
        var check=new CheckBox{Content="Hold the pointer still and block gesture taps",IsChecked=cfg.Block,Margin=new Thickness(0,14,0,8)};
        Editor.Children.Add(check);
        check.Click+=(s,e)=>{cfg.Block=check.IsChecked==true;Save();};
        var startup=new CheckBox{Content="Start with Windows",Margin=new Thickness(0,6,0,8),
            ToolTip="Open in the system tray when you sign in."};
        Editor.Children.Add(startup);
        try{startup.IsChecked=Startup.Enabled;}
        catch(Exception err){startup.IsEnabled=false;startup.ToolTip=err.Message;}
        startup.Click+=(s,e)=>{
            bool enable=startup.IsChecked==true;
            try{Startup.Enabled=enable;}
            catch(Exception err){
                startup.IsChecked=!enable;
                MessageBox.Show(window,err.Message,"Could not change startup");
            }
        };
    }
}
