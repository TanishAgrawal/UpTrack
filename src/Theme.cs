using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Forms=System.Windows.Forms;
using DrawingColor=System.Drawing.Color;

internal partial class App {
    static SolidColorBrush Tone(byte value,byte alpha=255){
        var brush=new SolidColorBrush(Color.FromArgb(alpha,value,value,value));
        brush.Freeze();
        return brush;
    }
    static void SetColors(ResourceDictionary colors,bool light){
        colors["Mono"]=new FontFamily("Consolas");
        colors["Canvas"]=light?Tone(250):Tone(13);
        colors["Paper"]=light?Tone(237):Tone(22);
        colors["Surface"]=light?Tone(245):Tone(36);
        colors["Rule"]=light?Tone(209):Tone(53);
        colors["Edge"]=light?Tone(184):Tone(74);
        colors["Muted"]=light?Tone(91):Tone(165);
        colors["Secondary"]=light?Tone(67):Tone(191);
        colors["Ink"]=light?Tone(41):Tone(216);
        colors["PadLine"]=light?Tone(167):Tone(80);
        colors["PadCell"]=light?Tone(220):Tone(45);
        colors["Halo"]=light?Tone(0,48):Tone(216,56);
    }
    void ApplyTheme(){
        bool light=cfg.LightTheme;
        var colors=window.Resources;
        SetColors(colors,light);
        view.ApplyTheme(colors);
        if(overlay!=null)overlay.ApplyTheme(colors);
        var button=Btn("Theme");
        button.Content=light?"\uE708":"\uE706";
        string label=light?"Switch to dark theme":"Switch to light theme";
        button.ToolTip=label;
        System.Windows.Automation.AutomationProperties.SetName(button,label);
        if(tray!=null)StyleMenu(tray.ContextMenuStrip);
    }
    sealed class MenuColors : Forms.ProfessionalColorTable {
        readonly ResourceDictionary palette;
        public MenuColors(ResourceDictionary resources){palette=resources;}
        public DrawingColor Get(string key){
            var c=((SolidColorBrush)palette[key]).Color;
            return DrawingColor.FromArgb(c.R,c.G,c.B);
        }
        public override DrawingColor ToolStripDropDownBackground {get{return Get("Paper");}}
        public override DrawingColor MenuItemSelected {get{return Get("Rule");}}
        public override DrawingColor MenuItemBorder {get{return MenuItemSelected;}}
        public override DrawingColor MenuBorder {get{return Get("Edge");}}
    }
    void StyleMenu(Forms.ContextMenuStrip menu){
        var palette=new ResourceDictionary();
        SetColors(palette,cfg.LightTheme);
        var colors=new MenuColors(palette);
        menu.Renderer=new Forms.ToolStripProfessionalRenderer(colors);
        menu.ForeColor=colors.Get("Ink");
    }
}
