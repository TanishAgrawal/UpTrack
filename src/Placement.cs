using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

internal partial class App {
    const string DragFormat="Trackpad.Control";
    string tool,previousHint,previousFeedback,target,problem;
    int insertion;
    bool reordering;

    void ConnectTools(){
        Btn("Settings").Click+=(s,e)=>Edit();
        view.SizeFeedback=Say;
        view.Resized=()=>Save();
        view.Pick=(zone,i)=>{
            if(!view.Editing || tool!=null)return;
            Edit(zone=="None"?"":zone,Math.Max(0,i));
        };
        foreach(string name in new[]{"Button","Slider","Shape"}){
            string kind=name;
            Button button=Btn(kind+"Tool");
            Point start=new Point();
            button.PreviewMouseLeftButtonDown+=(s,e)=>start=e.GetPosition(button);
            button.PreviewMouseMove+=(s,e)=>{
                if(!button.IsMouseCaptured || e.LeftButton!=MouseButtonState.Pressed || !view.Editing || recordKey)return;
                if(Dragged(e.GetPosition(button)-start))DragControl(button,kind);
            };
        }
        // The map handles selection and resize grips before this handler runs.
        Point pressed=new Point();
        view.MouseLeftButtonDown+=(s,e)=>{
            if(view.Editing && !view.IsMouseCaptured && layout.IsRow(selection) && layout.Items(selection).Count>1){
                pressed=e.GetPosition(view);
                view.CaptureMouse();
            }
        };
        view.MouseMove+=(s,e)=>{
            if(view.Editing && view.IsMouseCaptured && !view.Resizing && e.LeftButton==MouseButtonState.Pressed &&
               Dragged(e.GetPosition(view)-pressed))DragControl(view,"Button");
        };
        view.AllowDrop=true;
        DragEventHandler hover=(s,e)=>{
            if(tool==null || !e.Data.GetDataPresent(DragFormat))return;
            PreviewAt(e.GetPosition(view));
            e.Effects=problem==null?DragDropEffects.Copy:DragDropEffects.None;
            e.Handled=true;
        };
        view.DragEnter+=hover;view.DragOver+=hover;
        view.DragLeave+=(s,e)=>{if(tool!=null)ClearSample();};
        view.Drop+=(s,e)=>{
            if(tool==null || !e.Data.GetDataPresent(DragFormat))return;
            PreviewAt(e.GetPosition(view));
            e.Effects=problem==null?DragDropEffects.Copy:DragDropEffects.None;
            e.Handled=true;PlaceSample();
        };
    }
    static bool Dragged(Vector d){
        return Math.Abs(d.X)>=SystemParameters.MinimumHorizontalDragDistance ||
               Math.Abs(d.Y)>=SystemParameters.MinimumVerticalDragDistance;
    }
    void DragControl(FrameworkElement source,string kind){
        source.ReleaseMouseCapture();
        BeginToolDrag(kind,source==view);
        try{DragDrop.DoDragDrop(source,new DataObject(DragFormat,kind),DragDropEffects.Copy);}
        finally{
            if(tool!=null){
                string error=problem;
                CancelPlacement();
                if(error!=null){Say("Can't place control");Text("Hint").Text=error;}
            }
        }
    }
    void BeginToolDrag(string kind,bool reorder=false){
        CancelPlacement();
        previousHint=Text("Hint").Text;previousFeedback=Text("Feedback").Text;
        tool=kind;reordering=reorder;
        if(!reordering)Btn(tool+"Tool").Style=(Style)window.FindResource("Primary");
        ClearSample();
    }
    void ClearSample(){
        view.Preview=null;view.InvalidZone=null;target=null;problem=null;
        if(reordering){
            Say("Reorder buttons");
            Text("Hint").Text="Drag along this side and release to move the button.";
            return;
        }
        Say(tool=="Shape"?"Place a shape in the middle":"Place a "+tool.ToLowerInvariant()+" on the pad");
        Text("Hint").Text=tool=="Slider"?"A slider fills its section. Esc cancels.":tool=="Button"?"Drop between buttons, on a side or in the center. Esc cancels.":"Shapes share the center. Esc cancels.";
    }
    void CancelPlacement(){
        if(tool==null)return;
        if(!reordering)Btn(tool+"Tool").ClearValue(FrameworkElement.StyleProperty);
        reordering=false;
        tool=target=problem=null;view.Preview=null;view.InvalidZone=null;
        Text("Hint").Text=previousHint;Say(previousFeedback);
    }
    void PreviewAt(Point point){
        if(tool==null)return;
        Point p=view.Normalized(point);
        string zone=reordering?layout.Zone(p.X,p.Y):layout.Target(tool,p.X,p.Y);
        int at=reordering?layout.ButtonAt(p.X,p.Y):layout.Insertion(zone,p.X,p.Y);
        if(target==zone && insertion==at)return;
        target=zone;insertion=at;
        // Recompute only on crossing a snap point, never save a hover.
        var sample=Settings.Copy(layout);
        if(reordering){
            problem=zone==selection && at>=0?null:"Move a button within its current row or column.";
            if(problem==null){
                var items=sample.Items(zone);
                var item=items[index];
                items.RemoveAt(index);items.Insert(at,item);
            }
        }else problem=sample.Place(tool,zone,at);
        view.Preview=problem==null?sample:null;
        view.InvalidZone=problem==null?null:zone;
        view.PreviewZone=zone;view.PreviewIndex=at;
        Say(problem==null?tool+"  /  "+(zone=="Draw"?"Center":zone):"Can't place "+tool.ToLowerInvariant()+" here");
        Text("Hint").Text=problem??(reordering?"Release to move. Esc cancels.":"Release to add. Esc cancels.");
    }
    void PlaceSample(){
        if(tool==null || target==null)return;
        if(problem!=null){
            string error=problem;CancelPlacement();Say("Can't place control");Text("Hint").Text=error;return;
        }
        Layout next=view.Preview;
        string zone=target;int at=insertion;
        cfg.MainLayout=layout=next;
        Save();Edit(zone,at);
    }
}
