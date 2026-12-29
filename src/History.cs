using System;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

internal partial class App {
    sealed class EditState {
        public string Data,Zone;
        public int Index;
    }
    readonly List<EditState> history=new List<EditState>();
    string savedState;
    object editGroup;

    string Snapshot(){
        // Only track editable state. Leave onboarding and legacy layouts untouched.
        var state=new Settings{Key=cfg.Key,Enabled=cfg.Enabled,Block=cfg.Block,Overlay=cfg.Overlay};
        state.MainLayout=cfg.MainLayout;
        return new JavaScriptSerializer().Serialize(state);
    }
    void ConnectHistory(){
        savedState=Snapshot();
        Btn("Undo").Click+=(s,e)=>Undo();
        ((FrameworkElement)window.Content).PreviewMouseDown+=(s,e)=>{
            if(e.ChangedButton!=System.Windows.Input.MouseButton.Left)return;
            if(view.Editing && selection!="" && tool==null && OutsideEditor(e.OriginalSource as DependencyObject))Edit();
        };
    }
    bool OutsideEditor(DependencyObject node){
        while(node!=null){
            if(node==view || node==window.FindName("SettingsPanel") || node is System.Windows.Controls.Primitives.ButtonBase || node is ComboBoxItem)return false;
            var content=node as FrameworkContentElement;
            node=content==null?VisualTreeHelper.GetParent(node):content.Parent;
        }
        return true;
    }
    void Save(object group=null){
        string next=Snapshot();
        if(next!=savedState){
            if(group==null || group!=editGroup){
                history.Add(new EditState{Data=savedState,Zone=page<0?selection:"",Index=index});
                if(history.Count>60)history.RemoveAt(0);
            }
            savedState=next;editGroup=group;
            Btn("Undo").IsEnabled=true;
        }
        WriteSettings();
    }
    void Undo(){
        if(view.Resizing)view.EndResize();
        if(history.Count==0)return;
        var last=history[history.Count-1];
        history.RemoveAt(history.Count-1);
        var previous=new JavaScriptSerializer().Deserialize<Settings>(last.Data);
        cfg.Key=previous.Key;cfg.Enabled=previous.Enabled;cfg.Block=previous.Block;cfg.Overlay=previous.Overlay;
        cfg.MainLayout=layout=previous.MainLayout;
        editGroup=null;savedState=last.Data;
        Btn("Undo").IsEnabled=history.Count>0;
        WriteSettings();
        if(page>=0){Guide(page);return;}
        string zone=last.Zone;
        if(zone!="" && !(zone=="Draw"?layout.CanDraw():layout.Active(zone)))zone="";
        int slot=zone=="Draw" || layout.IsRow(zone)?Math.Max(0,Math.Min(last.Index,layout.Items(zone).Count-1)):0;
        Edit(zone,slot);Say("Change undone");
    }
}
