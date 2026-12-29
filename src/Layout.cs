using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

public class DisabledSlot {
    public string Zone;
    public int Index;
    public Slot Item;
}

public class Layout {
    // Retained only to round-trip older settings files.
    public string Process="";
    public const int MinWidth=10, MinHeight=12;
    public int CenterShare=50;
    public Edge Center=new Edge{Visible=false};
    public int LeftWidth=12, RightWidth=12, Top=18, Bottom=14, BrightnessStep=4, SeekSeconds=5, VolumeStep=3, Tolerance=16;
    public int Side {set{LeftWidth=RightWidth=value;}}
    public bool ShowTop=true,ShowShapes=true;
    public Edge Left=new Edge("Brightness up","Brightness down",4), Right=new Edge("Volume up","Volume down",3),
                Lower=new Edge{Visible=false}, Upper=new Edge{Visible=false};
    public List<Slot> Buttons=new List<Slot>{new Slot("Notes"),new Slot("Screenshot"),new Slot("Desktop","Show desktop"),new Slot("Play / pause","Play / pause"),new Slot("Mute","Mute")};
    public List<Slot> Shapes=new List<Slot>{new Slot("Circle")};
    public List<DisabledSlot> Disabled=new List<DisabledSlot>();
    public static readonly string[] Sections={"Top","Left","Right","Bottom","Center"};
    public static readonly string[] Sides={"Top","Left","Right","Bottom"};
    public Layout(){EqualWidths();Shapes[0].Examples.Add(Recognizer.Circle());}
    public static bool Horizontal(string zone){return zone=="Top" || zone=="Bottom" || zone=="Center";}
    public Edge Slider(string zone){return zone=="Top"?Upper:zone=="Left"?Left:zone=="Right"?Right:zone=="Bottom"?Lower:zone=="Center"?Center:null;}
    public List<Slot> Items(string zone){
        return zone=="Draw"?Shapes:zone=="Top"?Buttons:Slider(zone).Items;
    }
    public bool GroupVisible(string zone){
        return zone=="Draw"?ShowShapes:zone=="Top"?ShowTop:Slider(zone).ShowButtons;
    }
    public void ShowGroup(string zone,bool visible){
        if(zone=="Draw")ShowShapes=visible;
        else if(zone=="Top")ShowTop=visible;
        else Slider(zone).ShowButtons=visible;
    }
    public bool IsRow(string zone){
        return Slider(zone)!=null && GroupVisible(zone) && Items(zone).Count>0;
    }
    public bool Active(string zone){return IsRow(zone) || Slider(zone).IsVisible();}
    public bool CanDraw(){return ShowShapes && Shapes.Count>0;}
    public bool HasAreas(){return CanDraw() || Sections.Any(Active);}
    public int TopHeight(){return Active("Top")?Top:0;}
    public int StartX(){return Active("Left")?LeftWidth:0;}
    public int EndX(){return Active("Right")?100-RightWidth:100;}
    public int EndY(){return Active("Bottom")?100-Bottom:100;}

    // With shapes on, a center row takes a share of the available middle height.
    double CenterEnd(){
        int start=TopHeight(),end=EndY();
        if(!Active("Center"))return start/100.0;
        if(!CanDraw())return end/100.0;
        return (start+Math.Max(MinHeight,Math.Min(end-start-24,(end-start)*CenterShare/100.0)))/100;
    }
    // Top owns both upper corners. The bottom section fits between the columns.
    public Rect Bounds(string zone){
        double top=TopHeight()*.01,left=StartX()*.01,right=EndX()*.01,end=EndY()*.01;
        switch(zone){
            case "Top":return new Rect(0,0,1,top);
            case "Left":return new Rect(0,top,left,1-top);
            case "Right":return new Rect(right,top,1-right,1-top);
            case "Bottom":return new Rect(left,end,Math.Max(0,right-left),1-end);
            case "Center":return new Rect(left,top,Math.Max(0,right-left),Math.Max(0,CenterEnd()-top));
            default:return new Rect(left,CenterEnd(),Math.Max(0,right-left),Math.Max(0,end-CenterEnd()));
        }
    }
    public string Zone(double x,double y){
        if(Active("Top") && (y<Top/100.0 || Top==100))return "Top";
        if(Active("Left") && (x<LeftWidth/100.0 || LeftWidth==100))return "Left";
        if(Active("Right") && (x>EndX()/100.0 || StartX()==EndX()))return "Right";
        if(Active("Bottom") && (y>EndY()/100.0 || TopHeight()==EndY()))return "Bottom";
        if(Active("Center") && (!CanDraw() || y<CenterEnd()))return "Center";
        return CanDraw()?"Draw":"None";
    }
    public double Along(string zone,double x,double y){
        Rect r=Bounds(zone);
        return Horizontal(zone)?(x-r.X)/r.Width:(y-r.Y)/r.Height;
    }
    public int ButtonAt(double x,double y){
        string zone=Zone(x,y);
        if(!IsRow(zone))return -1;
        double t=Along(zone,x,y);
        for(int i=0;i<Items(zone).Count-1;i++)if(t<Boundary(i+1,zone)-1e-10)return i;
        return Items(zone).Count-1;
    }
    public int SizeOf(string zone){
        if(zone=="Center")return (int)Math.Round(Bounds(zone).Height*100);
        return zone=="Left"?LeftWidth:zone=="Right"?RightWidth:zone=="Bottom"?Bottom:Top;
    }
    int Depth(string zone){
        if(!Active(zone))return 0;
        return Horizontal(zone)?MinHeight:IsRow(zone)?14:7;
    }
    int LengthNeeded(string zone){
        if(!Active(zone))return 0;
        return IsRow(zone)?Math.Max(20,Items(zone).Count*MinWidth):24;
    }
    int MiddleWidth(){return Math.Max(Math.Max(CanDraw()?24:0,LengthNeeded("Center")),LengthNeeded("Bottom"));}
    int MiddleHeight(){return (CanDraw()?24:0)+Depth("Center");}
    int BelowTop(){
        return Math.Max(Math.Max(LengthNeeded("Left"),LengthNeeded("Right")),Depth("Bottom")+MiddleHeight());
    }
    public bool Fits(){
        return Buttons.Count<=10 && Depth("Left")+MiddleWidth()+Depth("Right")<=100 && Depth("Top")+BelowTop()<=100;
    }
    static int Clamp(int n,int min,int max){return Math.Max(min,Math.Min(max,n));}
    // Transfer space when the opposite section reaches the moving divider.
    public void Resize(string zone,double requested){
        int size=(int)Math.Round(requested);
        bool joinedX=StartX()==EndX(), joinedY=TopHeight()==EndY();
        int width=100-MiddleWidth(),height=100-MiddleHeight();
        switch(zone){
            case "Left":
                LeftWidth=Clamp(size,Depth(zone),width-Depth("Right"));
                if(Active("Right") && (joinedX || RightWidth>width-LeftWidth))RightWidth=width-LeftWidth;
                break;
            case "Right":
                RightWidth=Clamp(size,Depth(zone),width-Depth("Left"));
                if(Active("Left") && (joinedX || LeftWidth>width-RightWidth))LeftWidth=width-RightWidth;
                break;
            case "Top":
                Top=Clamp(size,MinHeight,100-BelowTop());
                if(Active("Bottom") && (joinedY || Bottom>height-Top))Bottom=height-Top;
                break;
            case "Bottom":
                Bottom=Clamp(size,MinHeight,height-Depth("Top"));
                if(Active("Top") && (joinedY || Top>height-Bottom))Top=Math.Min(100-BelowTop(),height-Bottom);
                break;
            case "Center":
                if(CanDraw()){
                    int span=EndY()-TopHeight();
                    CenterShare=(int)Math.Round(100.0*Math.Max(MinHeight,Math.Min(span-24,requested))/span);
                }
                break;
        }
        foreach(string side in Sections)if(IsRow(side))FitWidths(side);
    }
    public static double Snap(double value,double span,double original){
        // Distances are in pad or row percentages. Preserve exact drag reversal.
        if(Math.Abs(value-original)<.01)return original;
        double best=value,limit=Math.Min(1.6,span*.04);
        foreach(double ratio in new[]{.25,1.0/3,.5,2.0/3,.75,1.0}){
            double distance=Math.Abs(value-span*ratio);
            if(distance<=limit){limit=distance;best=span*ratio;}
        }
        return best;
    }
    public void PrepareSizes(){
        foreach(string side in Sections){
            Edge edge=Slider(side);
            edge.Visible=!IsRow(side) && edge.IsVisible();
        }
        if(!Fits())throw new System.IO.InvalidDataException("The saved controls do not fit on the pad.");
        if(Active("Top"))Top=Clamp(Top,MinHeight,100-BelowTop());
        if(StartX()+MiddleWidth()>EndX() && Active("Left") && Active("Right")){
            // Open space around the old seam when inserting a middle control.
            int excess=StartX()+MiddleWidth()-EndX();
            LeftWidth=Math.Max(Depth("Left"),LeftWidth-Math.Min(LeftWidth-Depth("Left"),
                Math.Max(excess/2,excess-RightWidth+Depth("Right"))));
        }
        if(Active("Left"))LeftWidth=Clamp(LeftWidth,Depth("Left"),100-MiddleWidth()-Depth("Right"));
        if(Active("Right"))RightWidth=Clamp(RightWidth,Depth("Right"),100-StartX()-MiddleWidth());
        if(Active("Bottom"))Bottom=Clamp(Bottom,MinHeight,100-TopHeight()-MiddleHeight());
        foreach(string side in Sections)if(IsRow(side))FitWidths(side);
    }
    // Aim for 16% of the physical pad per label, sharing evenly in a dense row.
    public double Minimum(string zone){
        Rect r=Bounds(zone);
        double share=100.0/Items(zone).Count;
        double span=Horizontal(zone)?r.Width:r.Height;
        return Math.Min(share,Math.Max(MinWidth/span,Math.Min(16/span,share*.85)));
    }
    double HardMinimum(string zone){
        var r=Bounds(zone);
        return MinWidth/(Horizontal(zone)?r.Width:r.Height);
    }
    // A tightly packed row can borrow space from the sections at its ends.
    void MakeRoom(string zone,double share){
        if(zone=="Top")return;
        int needed=(int)Math.Ceiling((Items(zone).Count-1)*MinWidth*100/Math.Max(1,100-share)-1e-8);
        if(!Horizontal(zone)){
            if(Active("Top") && 100-Top<needed)Resize("Top",100-needed);
            return;
        }
        int extra=needed-(EndX()-StartX());
        if(extra<=0)return;
        int fromLeft=Math.Max(0,StartX()-Depth("Left"));
        int fromRight=Math.Max(0,100-EndX()-Depth("Right"));
        int take=Math.Min(fromLeft,Math.Max(extra/2,extra-fromRight));
        if(take>0)Resize("Left",LeftWidth-take);
        if(extra>take && fromRight>0)Resize("Right",RightWidth-Math.Min(extra-take,fromRight));
    }
    public void EqualWidths(string zone="Top"){
        var list=Items(zone);
        foreach(var b in list)b.Width=100.0/list.Count;
    }
    public void FitWidths(string zone="Top"){
        var list=Items(zone);
        if(list.Count==0)return;
        double min=Minimum(zone),space=100-min*list.Count;
        double floor=HardMinimum(zone);
        if(list.All(b=>b.Width>=floor-1e-8) && Math.Abs(list.Sum(b=>b.Width)-100)<1e-7)return;
        double total=list.Sum(b=>Math.Max(0,b.Width-min));
        if(total<=0 || space<=1e-8){EqualWidths(zone);return;}
        foreach(var b in list)b.Width=min+space*Math.Max(0,b.Width-min)/total;
    }
    public void ResizeButton(int index,double width,double[] original,string zone="Top"){
        var list=Items(zone);
        if(list.Count<2)return;
        if(width>original[index])MakeRoom(zone,width);
        double floor=Math.Min(100.0/list.Count,HardMinimum(zone));
        double preferred=Math.Min(Minimum(zone),original.Min());
        // Keep the usual label space until the requested size needs more room.
        double min=Math.Max(floor,Math.Min(preferred,(100-width)/(list.Count-1)));
        width=Math.Max(min,Math.Min(100-min*(list.Count-1),width));
        double delta=width-original[index];
        list[index].Width=width;
        for(int side=1;side>=-1;side-=2){
            for(int i=index+side;i>=0 && i<list.Count;i+=side){
                double take=Math.Min(delta,original[i]-min);
                list[i].Width=Math.Max(min,original[i]-take);
                delta-=take;
            }
        }
    }
    public double Boundary(int count,string zone="Top"){
        var list=Items(zone);
        if(count==list.Count)return 1;
        double start=0;
        for(int j=0;j<count;j++)start+=list[j].Width;
        return start/100;
    }

    public void Disable(string zone,int index){
        if(zone!="Draw" && !IsRow(zone)){Slider(zone).Visible=false;return;}
        var list=Items(zone);
        list.RemoveAt(index);
        if(zone!="Draw")FitWidths(zone);
    }
    // An inactive side still has a drop target at the rim, even with a full pad.
    public string Target(string kind,double x,double y){
        string hit=Zone(x,y);
        bool middle=hit=="Center" || hit=="Draw" || hit=="None";
        bool closed=EndX()-StartX()<18 || EndY()-TopHeight()<18;
        double midY=(TopHeight()+EndY())/200.0;
        bool reopen=closed && Math.Abs(x-.5)<.13 && (Math.Abs(y-.5)<.13 || Math.Abs(y-midY)<.10);
        if(kind=="Shape"){
            if(reopen)return "Draw";
            if(!middle || x<.075 || x>.925 || y<.075 || y>.925)return "Outside";
            return "Draw";
        }
        double[] distances={y,x,1-x,1-y};
        double best=middle?.15:.075;
        string target=middle || reopen?"Center":hit;
        for(int i=0;i<Sides.Length;i++){
            if(distances[i]<best && !Active(Sides[i])){best=distances[i];target=Sides[i];}
        }
        return target;
    }
    public int Insertion(string zone,double x,double y){
        if(zone=="Draw")return CanDraw()?Shapes.Count:0;
        if(!IsRow(zone))return 0;
        double t=Along(zone,x,y);
        for(int i=0;i<Items(zone).Count;i++)
            if(t<(Boundary(i,zone)+Boundary(i+1,zone))/2)return i;
        return Items(zone).Count;
    }
    // Undo retains the previous group when a new group replaces it.
    void StartGroup(string zone){
        if(GroupVisible(zone))return;
        var list=Items(zone);
        list.Clear();ShowGroup(zone,true);
    }
    static Slot NamedSlot(List<Slot> list,string kind){
        int n=list.Count+1;
        while(list.Any(b=>b.Name==kind+" "+n))n++;
        return new Slot(kind+" "+n);
    }
    public string Place(string kind,string zone,int at){
        if(kind=="Shape"){
            if(zone!="Draw")return "Shapes only fit in the middle of the pad.";
            StartGroup(zone);
            Shapes.Insert(Math.Min(at,Shapes.Count),NamedSlot(Shapes,"Shape"));
        }else{
            var edge=Slider(zone);
            if(edge==null)return "Drop a "+kind.ToLowerInvariant()+" on the map.";
            if(kind=="Slider"){
                if(IsRow(zone))return "A slider needs a full section. Disable the buttons first.";
                if(edge.IsVisible())return "This section already has a slider. Select it to edit it.";
                edge.Visible=true;
            }else{
                if(edge.IsVisible())return "Disable this slider before adding buttons here.";
                StartGroup(zone);
                var list=Items(zone);
                var item=NamedSlot(list,"Button");
                item.Width=100.0/(list.Count+1);
                foreach(var peer in list)peer.Width*=list.Count/(list.Count+1.0);
                list.Insert(Math.Min(at,list.Count),item);
            }
        }
        if(!Fits())return "No room for another control here. Try a different section.";
        PrepareSizes();
        return null;
    }
}
