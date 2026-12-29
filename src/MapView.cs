using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Interop;
using System.Globalization;
using System.Runtime.InteropServices;

internal sealed partial class MapView : FrameworkElement {
    public Layout Map=new Layout();
    public Stroke Live;
    public string Highlight="";
    public int Selected=-1;
    public bool Compact;
    public string Message="";
    int Level(){
        int value;
        if(Message.EndsWith("%") && (Message.StartsWith("Volume ") || Message.StartsWith("Brightness ")) &&
           int.TryParse(Message.Substring(Message.LastIndexOf(' ')+1).TrimEnd('%'),out value))return Math.Min(100,Math.Max(0,value));
        return -1;
    }
    void Meter(DrawingContext dc,double x,double y,double width,int value){
        Box(dc,new Rect(x,y,width,5),Line,null,2.5);
        if(value>0) Box(dc,new Rect(x,y,width*value/100,5),Ink,null,2.5);
    }
    public Action<string,int> Pick;
    public Action Resized;
    public bool Editing;
    public Layout Preview;
    public string PreviewZone,InvalidZone;
    public int PreviewIndex;
    Rect sectionGrip=Rect.Empty,buttonGrip=Rect.Empty;
    enum GripType { None, Section, Button }
    GripType dragging;
    public bool Resizing {get{return dragging!=GripType.None;}}
    Point origin;
    double initial;
    double[] original;
    Layout beforeResize;
    public Action<string> SizeFeedback;
    void RestoreSizes(){
        Map.Top=beforeResize.Top;Map.Bottom=beforeResize.Bottom;
        Map.LeftWidth=beforeResize.LeftWidth;Map.RightWidth=beforeResize.RightWidth;
        Map.CenterShare=beforeResize.CenterShare;
        foreach(string side in Layout.Sections){
            if(!Map.IsRow(side))continue;
            var row=Map.Items(side);
            for(int i=0;i<row.Count;i++)row[i].Width=beforeResize.Items(side)[i].Width;
        }
    }
    public void EndResize(){
        bool changed=dragging!=GripType.None;
        dragging=GripType.None;
        if(IsMouseCaptured)ReleaseMouseCapture();
        beforeResize=null;
        if(changed && Resized!=null)Resized();
    }
    GripType GripAt(Point p){
        if(!Editing || Live!=null || Preview!=null || Map.Slider(Highlight)==null)return GripType.None;
        p.Offset(-7,-7);
        if(sectionGrip.Contains(p))return GripType.Section;
        if(buttonGrip.Contains(p))return GripType.Button;
        return GripType.None;
    }
    bool Across(GripType grip){
        return (grip==GripType.Button)==Layout.Horizontal(Highlight);
    }
    void StartResize(GripType grip,Point p){
        dragging=grip;origin=p;beforeResize=Settings.Copy(Map);
        original=Map.Items(Highlight).ConvertAll(b=>b.Width).ToArray();
        initial=grip==GripType.Button?original[Selected]:Highlight=="Center"?Map.Bounds("Center").Height*100:Map.SizeOf(Highlight);
    }
    void DragTo(Point p){
        double delta=Across(dragging)?(p.X-origin.X)/(ActualWidth-14):(p.Y-origin.Y)/(ActualHeight-14);
        RestoreSizes();
        double value;
        if(dragging==GripType.Button){
            Rect r=Map.Bounds(Highlight);
            if(Selected==original.Length-1)delta=-delta;
            delta/=Layout.Horizontal(Highlight)?r.Width:r.Height;
            double requested=Layout.Snap(initial+100*delta,100,initial);
            if(Selected>0 && Selected<original.Length-1 && requested==initial+100*delta){
                double offset=Map.Boundary(Selected,Highlight)*100;
                requested=Layout.Snap(offset+requested,100,offset+initial)-offset;
            }
            Map.ResizeButton(Selected,requested,original,Highlight);
            value=Map.Items(Highlight)[Selected].Width;
        }else{
            if(Highlight=="Bottom" || Highlight=="Right" || CenterGripOnTop(Map,Highlight))delta=-delta;
            double span=Highlight=="Center" && Map.CanDraw()?Map.EndY()-Map.TopHeight():100;
            double requested=Layout.Snap(initial+100*delta,span,initial);
            if(Highlight=="Center" && !Map.CanDraw()){
                if(Map.Active("Bottom"))Map.Resize("Bottom",100-Map.TopHeight()-(int)Math.Round(requested));
                else Map.Resize("Top",Map.EndY()-(int)Math.Round(requested));
            }else if(requested!=initial)Map.Resize(Highlight,requested);
            value=Map.Bounds(Highlight).Height*100;
            if(!Layout.Horizontal(Highlight))value=Map.SizeOf(Highlight);
            if(Highlight=="Center" && Map.CanDraw())value=value*100/span;
        }
        if(SizeFeedback!=null)SizeFeedback((dragging==GripType.Button?"Button":Highlight)+"   "+value.ToString("0.#")+"%");
        InvalidateVisual();
    }
    static bool CenterGripOnTop(Layout map,string zone){
        return zone=="Center" && !map.CanDraw() && !map.Active("Bottom");
    }
    Rect Grip(DrawingContext dc,bool across,double x,double y,double length,Brush fill){
        double w=across?3:length,h=across?length:3;
        var r=new Rect(x-w/2,y-h/2,w,h);
        Box(dc,r,fill,null,2);
        r.Inflate(5,5);return r;
    }
    public Point Normalized(Point p){
        return new Point(Math.Min(1,Math.Max(0,(p.X-7)/(ActualWidth-14))),
                         Math.Min(1,Math.Max(0,(p.Y-7)/(ActualHeight-14))));
    }

    Brush Back,Line,Ink,Muted,Cell,Halo;
    public void ApplyTheme(ResourceDictionary colors){
        ClearSections();
        Back=(Brush)colors["Paper"];
        Line=(Brush)colors["PadLine"];
        Ink=(Brush)colors["Ink"];
        Muted=(Brush)colors["Muted"];
        Cell=(Brush)colors["PadCell"];
        Halo=(Brush)colors["Halo"];
        InvalidateVisual();
    }
    static readonly Typeface Readout=new Typeface("Consolas");
    static readonly Typeface Font=new Typeface(new FontFamily("Consolas"),FontStyles.Normal,FontWeights.SemiBold,FontStretches.Normal);
    static void Label(DrawingContext dc,string text,double x,double y,Brush color,double size,double width){
        var f=new FormattedText(text??"",CultureInfo.CurrentCulture,FlowDirection.LeftToRight,text!=null && text.EndsWith("%")?Readout:Font,size,color,1.0);
        f.MaxTextWidth=Math.Max(2,width);f.MaxLineCount=1;f.Trimming=TextTrimming.CharacterEllipsis;
        f.TextAlignment=TextAlignment.Center;
        dc.DrawText(f,new Point(x-f.MaxTextWidth/2,y-f.Height/2));
    }
    static void Box(DrawingContext dc,Rect rect,Brush fill,Brush stroke,double r){
        dc.DrawRoundedRectangle(fill,stroke==null?null:new Pen(stroke,1.3),rect,r,r);
    }
    public MapView(){
        LostMouseCapture+=(s,e)=>EndResize();
        MouseLeftButtonUp+=(s,e)=>EndResize();
        MouseMove+=(s,e)=>{
            if(!Editing)return;
            Point p=e.GetPosition(this);
            var grip=dragging==GripType.None?GripAt(p):dragging;
            Cursor=grip==GripType.None?Cursors.Hand:Across(grip)?Cursors.SizeWE:Cursors.SizeNS;
            if(dragging!=GripType.None)DragTo(p);
            else {
                Point t=Normalized(p);
                int i=Map.ButtonAt(t.X,t.Y);
                ToolTip=i<0 || Preview!=null?null:Map.Items(Map.Zone(t.X,t.Y))[i].Name;
            }
        };
        MouseLeftButtonDown+=(s,e)=>{
            if(Pick==null || !Editing)return;
            Point p=e.GetPosition(this);
            var grip=GripAt(p);
            if(grip!=GripType.None && CaptureMouse()){
                StartResize(grip,p);return;
            }
            if(p.X<7 || p.Y<7 || p.X>ActualWidth-7 || p.Y>ActualHeight-7){Pick("None",-1);return;}
            Point t=Normalized(p);
            Pick(Map.Zone(t.X,t.Y),Map.ButtonAt(t.X,t.Y));
        };
    }
    static void ButtonLabel(DrawingContext dc,string name,Rect r,Brush ink){
        var text=new FormattedText(name??"",CultureInfo.CurrentCulture,FlowDirection.LeftToRight,Font,12,ink,1.0);
        double width=Math.Max(4,r.Width-4);
        double size=Math.Max(9.5,Math.Min(12,12*width/Math.Max(1,text.Width)));
        text.SetFontSize(size);
        // Condense a short label slightly before wrapping a long one.
        double scale=Math.Max(.80,Math.Min(1,width/Math.Max(1,text.Width)));
        double center=r.X+r.Width/2;
        bool wrap=r.Height>=23;
        if(wrap && text.Width*scale>width && !String.IsNullOrEmpty(name) && !name.Contains(" ")){
            int[] chars=StringInfo.ParseCombiningCharacters(name);
            if(chars.Length>=6){
                int split=(chars.Length+1)/2;
                text=new FormattedText(name.Insert(chars[split],"\n"),CultureInfo.CurrentCulture,FlowDirection.LeftToRight,Font,size,ink,1.0);
            }
        }
        text.MaxTextWidth=width/scale+.1;
        text.MaxLineCount=wrap?2:1;
        text.TextAlignment=TextAlignment.Center;
        text.Trimming=TextTrimming.None;
        dc.PushTransform(new ScaleTransform(scale,1,center,0));
        dc.DrawText(text,new Point(center-text.MaxTextWidth/2,r.Y+(r.Height-text.Height)/2));
        dc.Pop();
    }
    static Rect Pixels(Rect r,double w,double h){
        return new Rect(r.X*w,r.Y*h,r.Width*w,r.Height*h);
    }
    void Section(DrawingContext dc,Layout map,string side,Rect r,string zone,int index){
        bool hot=zone==side, row=map.IsRow(side), horizontal=Layout.Horizontal(side);
        bool grips=hot && Editing && Live==null && Preview==null && InvalidZone==null;
        bool sectionHandle=grips && (side!="Center" || map.CanDraw() || map.Active("Top") || map.Active("Bottom"));
        bool topGrip=side=="Bottom" || CenterGripOnTop(map,side);
        double cx=r.X+r.Width/2,cy=r.Y+r.Height/2;
        if(row){
            var items=map.Items(side);
            for(int i=0;i<items.Count;i++){
                double a=map.Boundary(i,side),b=map.Boundary(i+1,side);
                Rect cell=horizontal?new Rect(r.X+a*r.Width,r.Y,(b-a)*r.Width,r.Height)
                    :new Rect(r.X,r.Y+a*r.Height,r.Width,(b-a)*r.Height);
                cell.Inflate(-1.6,-1.6);
                bool selected=hot && index==i;
                var item=items[i];
                Box(dc,cell,selected?Ink:Cell,selected?Ink:Line,6);
                bool last=i==items.Count-1;
                if(grips && selected && items.Count>1){
                    if(horizontal){
                        buttonGrip=Grip(dc,true,last?cell.Left+4:cell.Right-4,cy,Math.Min(18,cell.Height-14),Back);
                        cell.Width-=6;if(last)cell.X+=6;
                    }else{
                        buttonGrip=Grip(dc,false,cx,last?cell.Top+4:cell.Bottom-4,Math.Min(20,cell.Width-14),Back);
                        cell.Height-=6;if(last)cell.Y+=6;
                    }
                }
                if(sectionHandle){
                    if(horizontal){cell.Height-=6;if(topGrip)cell.Y+=6;}
                    else {cell.Width-=6;if(side=="Right")cell.X+=6;}
                }
                ButtonLabel(dc,item.Name,cell,selected?Back:item.Action.Kind=="Unassigned"?Muted:Ink);
            }
        }else{
            Edge edge=map.Slider(side);
            Brush ink=hot?Back:edge.Enabled?Ink:Muted;
            var box=r;box.Inflate(-1.6,-1.6);
            Box(dc,box,hot?Ink:Cell,hot?Ink:Line,6);
            double length=horizontal?r.Width:r.Height;
            if(!horizontal)dc.PushTransform(new RotateTransform(-90,cx,cy));
            bool signs=edge.Enabled && length>=115;
            if(length<115)ButtonLabel(dc,Axis(edge),new Rect(cx-length/2+2,cy-9,length-4,18),ink);
            else Label(dc,Axis(edge),cx,cy,ink,13,length-(signs?44:8));
            if(signs){
                Label(dc,"+",cx+length/2-14,cy,ink,16,20);
                Label(dc,"-",cx-length/2+14,cy,ink,16,20);
            }
            if(!horizontal)dc.Pop();
        }
        if(sectionHandle){
            double x=horizontal?cx:side=="Left"?r.Right-6:r.Left+6;
            double y=!horizontal?cy:topGrip?r.Top+6:r.Bottom-6;
            // A shared handle may cross the gap between two adjacent buttons.
            if(row){
                Box(dc,new Rect(x-(horizontal?17:3),y-(horizontal?3:17),horizontal?34:6,horizontal?6:34),Ink,null,3);
            }
            sectionGrip=Grip(dc,!horizontal,x,y,27,Back);
        }
    }

    static string Axis(Edge edge){
        if(!edge.Enabled)return "Slider";
        if(edge.Plus.Kind=="Volume up" && edge.Minus.Kind=="Volume down")return "Volume";
        if(edge.Plus.Kind=="Brightness up" && edge.Minus.Kind=="Brightness down")return "Brightness";
        if(edge.Plus.Kind=="Seek forward" && edge.Minus.Kind=="Seek back")return "Seek";
        return edge.Minus+"  /  "+edge.Plus;
    }
    // The overlay layout stays fixed for one hold. Reuse labels between pointer moves.
    public bool CacheSections;
    DrawingGroup sections;
    string cachedZone;
    int cachedIndex;
    Size cachedSize;
    public void ClearSections(){sections=null;}
    void DrawSections(DrawingContext dc,Layout map,double w,double h,string zone,int index){
        foreach(string side in Layout.Sections)
            if(map.Active(side))Section(dc,map,side,Pixels(map.Bounds(side),w,h),zone,index);
    }
    #if MEMORY
    internal static int Frames;
    #endif
    protected override void OnRender(DrawingContext dc){
        #if MEMORY
        if(CacheSections)Frames++;
        #endif
        sectionGrip=buttonGrip=Rect.Empty;
        double w=ActualWidth,h=ActualHeight;
        if(w<100||h<40)return;
        int level=Level();
        if(Compact){
            Box(dc,new Rect(0,0,w,h),Back,Line,16);
            Label(dc,Message,w/2,h/2-(level<0?0:5),Ink,16,w-22);
            if(level>=0) Meter(dc,38,h-12,w-76,level);
            return;
        }
        Layout map=Preview??Map;
        string zone=Live!=null?Live.Zone:Preview!=null?PreviewZone:Highlight;
        int index=Live!=null?Live.Selected:Preview!=null?PreviewIndex:Selected;
        Box(dc,new Rect(1,1,w-2,h-2),Back,Line,11);
        dc.PushTransform(new TranslateTransform(7,7));w-=14;h-=14;
        if(CacheSections){
            if(sections==null || cachedZone!=zone || cachedIndex!=index || cachedSize!=RenderSize){
                sections=new DrawingGroup();
                using(var context=sections.Open())DrawSections(context,map,w,h,zone,index);
                cachedZone=zone;cachedIndex=index;cachedSize=RenderSize;
            }
            dc.DrawDrawing(sections);
        }else DrawSections(dc,map,w,h,zone,index);
        Rect middle=Pixels(map.Bounds("Draw"),w,h);
        double center=middle.X+middle.Width/2,mid=middle.Y+middle.Height/2,span=middle.Width;
        if(zone=="Draw" && map.CanDraw()){
            var area=middle;area.Inflate(-2,-2);
            Box(dc,area,Cell,Ink,10);
        }
        if(level>=0 && (Live==null || Live.Zone!="Draw") && span>110 && middle.Height>50){
            Label(dc,Message,center,mid-12,Ink,16,span-15);
            Meter(dc,center-span*.26,mid+12,span*.52,level);
        }else if(map.CanDraw() && (Live==null || Live.Zone!="Draw")){
            bool large=middle.Height>90 && span>140;
            if(large)for(int j=-2;j<=2;j++)for(int i=-4;i<=4;i++)
                dc.DrawEllipse(Line,null,new Point(center+i*15,mid-17+j*12),1.5,1.5);
            string title=zone=="Draw" && index>=0 && index<map.Shapes.Count?map.Shapes[index].Name:"Draw a shape";
            Label(dc,title,center,mid+(large?31:0),zone=="Draw"?Ink:Muted,13,span-9);
        }else if(Editing && !map.HasAreas()){
            Label(dc,"Drag a control here",center,mid,Muted,15,span);
        }
        if(InvalidZone!=null){
            Rect bad=Pixels(map.Bounds(InvalidZone),w,h);
            if(bad.Width>6 && bad.Height>6){
                bad.Inflate(-2,-2);
                dc.DrawRoundedRectangle(Halo,new Pen(Ink,2){DashStyle=DashStyles.Dash},bad,6,6);
            }
        }

        if(Live!=null && Live.Path.Count>0){
            var pen=new Pen(Ink,3.8){StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
            Point last=new Point();
            for(int i=0;i<Live.Path.Count;i++){
                Point p=Live.Path[i];Point q=new Point(p.X*w,p.Y*h);
                if(i>0 && Live.Zone=="Draw")dc.DrawLine(pen,last,q);
                last=q;
            }
            dc.DrawEllipse(Halo,null,last,18,18);
            dc.DrawEllipse(Ink,new Pen(Back,2),last,8,8);
        }
        dc.Pop();
    }
}

internal sealed class Overlay : Window {
    [DllImport("user32.dll")] static extern int GetWindowLongW(IntPtr h,int index);
    [DllImport("user32.dll")] static extern int SetWindowLongW(IntPtr h,int index,int value);
    readonly MapView map=new MapView{CacheSections=true};
    readonly System.Windows.Controls.TextBlock caption=new System.Windows.Controls.TextBlock{FontSize=14,TextAlignment=TextAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis,Margin=new Thickness(3,6,3,0)};
    public Overlay(){
        WindowStyle=WindowStyle.None; ResizeMode=ResizeMode.NoResize;AllowsTransparency=true;
        Background=Brushes.Transparent;ShowActivated=false;ShowInTaskbar=false;Topmost=true;IsHitTestVisible=false;
        var stack=new System.Windows.Controls.StackPanel();
        stack.Children.Add(map);stack.Children.Add(caption);
        Content=new System.Windows.Controls.Border{CornerRadius=new CornerRadius(13),Padding=new Thickness(9),Child=stack};
        SourceInitialized+=(s,e)=>{
            IntPtr h=new WindowInteropHelper(this).Handle;
            SetWindowLongW(h,-20,GetWindowLongW(h,-20)|0x080000a0);
        };
    }
    public void ApplyTheme(ResourceDictionary colors){
        map.ApplyTheme(colors);
        caption.Foreground=(Brush)colors["Ink"];
        caption.FontFamily=(FontFamily)colors["Mono"];
        ((Border)Content).Background=(Brush)colors["Canvas"];
    }
    public void Dismiss(){
        Hide();map.Live=null;map.ClearSections();
    }
    public void Update(string mode,Layout layout,Stroke live,string text){
        bool small=mode=="Compact";
        if(small && IsVisible && map.Compact && caption.Text==text)return;
        map.Compact=small;map.Message=caption.Text=text;
        caption.Visibility=small?Visibility.Collapsed:Visibility.Visible;
        map.Map=layout;map.Live=live;
        map.InvalidateVisual();
        if(IsVisible && Width==(small?310:416))return;
        Width=small?310:416;map.Height=small?46:247; Height=map.Height+(small?18:48);
        Rect area=SystemParameters.WorkArea;
        Left=area.Left+(area.Width-Width)/2;Top=area.Bottom-Height-35;
        #if MEMORY
        Left=-10000;
        #endif
        if(!IsVisible) Show();
    }
}
