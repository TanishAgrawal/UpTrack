using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Web.Script.Serialization;
using System.Windows;

public class BindingAction {
    public string Kind="Unassigned", Value="";
    public BindingAction(){}
    public BindingAction(string kind) { Kind=kind; }
    public static readonly string[] Options={"Unassigned","Volume up","Volume down","Brightness up","Brightness down","Seek forward","Seek back","Play / pause","Mute","Next track","Previous track","Show desktop","Task View","Snipping Tool","Notepad","Scroll up","Scroll down","Zoom in","Zoom out","Next tab","Previous tab","Shortcut","Open app","Open website"};
    public override string ToString(){return Kind=="Shortcut" ? Value : Kind;}
}
public class Slot {
    public string Name;
    public double Width;
    public BindingAction Action=new BindingAction();
    public List<double[]> Examples=new List<double[]>();
    public Slot(){}
    public Slot(string name,string kind="Unassigned"){Name=name;Action=new BindingAction(kind);}
}
public class Edge {
    // Older profiles have no visibility flag. Keep assigned edges visible on upgrade.
    public bool? Visible;
    public bool ShowButtons=true;
    public List<Slot> Items=new List<Slot>();
    public bool IsVisible(){return Visible??Enabled;}
    public BindingAction Plus=new BindingAction(), Minus=new BindingAction();
    public int Distance=4;
    public Edge(){}
    public Edge(string plus,string minus,int distance){Plus=new BindingAction(plus);Minus=new BindingAction(minus);Distance=distance;Visible=true;}
    public bool Enabled {get{return Plus.Kind!="Unassigned" || Minus.Kind!="Unassigned";}}
}
public class Settings {
    // Fn is a HID control, not a virtual key. Keep this preference across device changes.
    public const int Fn=-1,RightCtrl=0xA3;
    public int Key=Fn,KeyVersion;
    public int EffectiveKey(bool fnAvailable){
        return Key==Fn && !fnAvailable?RightCtrl:Key;
    }
    public bool Block=true, Enabled, Guided, LightTheme;
    public string Overlay="Full map";
    // Older settings keep extra layouts after the default. Preserve them on save.
    public List<Layout> Layouts=new List<Layout>{new Layout()};
    internal Layout MainLayout {get{return Layouts[0];} set{Layouts[0]=value;}}
    public static readonly string FilePath=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"UpTrack","settings.json");
    public static T Copy<T>(T model){
        var js=new JavaScriptSerializer();
        return js.Deserialize<T>(js.Serialize(model));
    }
    public static Settings Parse(string json){
        var s=new JavaScriptSerializer().Deserialize<Settings>(json);
        if(s==null || s.Layouts==null || s.Layouts.Count==0 || s.MainLayout==null || s.MainLayout.Buttons==null || s.MainLayout.Shapes==null) throw new InvalidDataException("Incomplete UpTrack settings.");
        if(s.Key==0 || (s.KeyVersion==0 && (s.Key==0xA4 || s.Key==0x12)))s.Key=Fn;
        s.KeyVersion=1;
        s.MainLayout.PrepareSizes();
        return s;
    }
    public static Settings Load(){
        var old=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Trackpad","settings.json");
        return LoadFrom(FilePath,old);
    }
    internal static Settings LoadFrom(string path,string old){
        if(File.Exists(path))return Parse(File.ReadAllText(path));
        if(!File.Exists(old))return new Settings();
        var settings=Parse(File.ReadAllText(old));
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.Copy(old,path,false);
        return settings;
    }
    public virtual void Save(){
        KeyVersion=1;
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
        string tmp=FilePath+".new";
        File.WriteAllText(tmp,new JavaScriptSerializer().Serialize(this));
        if(File.Exists(FilePath)) File.Replace(tmp,FilePath,FilePath+".bak");
        else File.Move(tmp,FilePath);
    }
}

internal static class Recognizer {
    const int N=48;
    public static double[] Circle(){
        var points=new List<Point>();
        for(int i=0;i<=N;i++) points.Add(new Point(Math.Cos(2*Math.PI*i/N),Math.Sin(2*Math.PI*i/N)));
        return Sample(points);
    }
    public static double[] Sample(IList<Point> path){
        if(path.Count<2) return null;
        double[] d=new double[path.Count];
        for(int i=1;i<path.Count;i++) d[i]=d[i-1]+(path[i]-path[i-1]).Length;
        if(d.Last()<.14) return null;
        double w=path.Max(p=>p.X)-path.Min(p=>p.X),h=path.Max(p=>p.Y)-path.Min(p=>p.Y);
        double scale=Math.Max(w,h);
        if(scale<.075 || d.Last()>scale*9) return null;
        var a=new double[N*2];
        int k=1;
        double mx=0,my=0;
        for(int i=0;i<N;i++){
            double at=d.Last()*i/N;
            while(k<path.Count-1 && d[k]<at) k++;
            Point p=path[k-1]+(path[k]-path[k-1])*((at-d[k-1])/Math.Max(1e-9,d[k]-d[k-1]));
            mx+=a[2*i]=p.X/scale;
            my+=a[2*i+1]=p.Y/scale;
        }
        for(int i=0;i<N;i++){ a[2*i]-=mx/N; a[2*i+1]-=my/N; }
        return a;
    }
    static double Sq(double a){return a*a;}
    static bool Closed(double[] a){return Sq(a[0]-a[2*N-2])+Sq(a[1]-a[2*N-1])<.105;}
    static double Compare(double[] a,double[] b){
        bool loop=Closed(a)&&Closed(b);
        double best=double.MaxValue;
        for(int start=0;start<(loop?N:1);start++)
        for(int dir=1;dir>=(loop?-1:1);dir-=2){
            double sum=0;
            for(int i=0;i<N;i++){
                int j=(start+dir*i+N)%N;
                sum+=Sq(a[i*2]-b[j*2])+Sq(a[i*2+1]-b[j*2+1]);
            }
            best=Math.Min(best,Math.Sqrt(sum/N));
        }
        return best;
    }
    public static Slot Match(Layout layout,List<Point> points){
        var sample=Sample(points);
        if(sample==null) return null;
        double best=layout.Tolerance*.01;
        Slot result=null;
        foreach(var shape in layout.Shapes) foreach(var template in shape.Examples){
            if(template.Length!=N*2) continue;
            double score=Compare(sample,template);
            if(score<best){result=shape;best=score;}
        }
        return result;
    }
}

internal class Stroke {
    public readonly Layout Map;
    public readonly string Zone;
    public readonly List<Point> Path=new List<Point>();
    public int Selected=-1;
    double anchor;
    public bool Outside, Moved;
    public Stroke(Layout layout,double x,double y,bool training){
        Map=layout;Zone=training?"Draw":layout.Zone(x,y);
        anchor=Layout.Horizontal(Zone)?x:1-y;
        Update(x,y);
    }
    public bool Captures {get{
        if(Zone=="None") return false;
        if(Zone=="Draw") return Map.CanDraw();
        if(Map.IsRow(Zone)) return true;
        return Map.Slider(Zone).Enabled;
    }}
    public BindingAction Update(double x,double y){
        var p=new Point(x,y);
        if(Path.Count==0 || (p-Path.Last()).Length>.001) {
            // Only shape recognition needs the full trace. Other controls use the endpoints.
            if(Zone!="Draw" && Path.Count==2)Path.RemoveAt(1);
            else if(Path.Count>=1500)Path.RemoveAt(1);
            Path.Add(p);
        }
        Moved|=(Path[0]-p).Length>.022;
        if(Map.IsRow(Zone)){
            Selected=Map.Zone(x,y)==Zone?Map.ButtonAt(x,y):-1;
            Outside=Selected<0;
        }
        var edge=Map.IsRow(Zone)?null:Map.Slider(Zone);
        if(edge==null || !edge.Enabled) return null;
        double current=Layout.Horizontal(Zone)?x:1-y;
        double step=Math.Max(1,edge.Distance)*.01;
        if(Math.Abs(current-anchor)+1e-7<step) return null;
        bool pos=current>anchor;
        anchor=current;
        return pos?edge.Plus:edge.Minus;
    }
    public Slot Finish(){
        if(Map.IsRow(Zone) && Selected>=0) return Map.Items(Zone)[Selected];
        if(Zone=="Draw" && Moved) return Recognizer.Match(Map,Path);
        return null;
    }
}
