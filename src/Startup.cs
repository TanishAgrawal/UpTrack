using System;
using Microsoft.Win32;

internal static class Startup {
    const string Run=@"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Name="TrackpadTransform";
    internal static string Command(string path){
        return "\""+path+"\" --startup";
    }
    static string Current {get{return Command(System.Windows.Forms.Application.ExecutablePath);}}
    public static bool Enabled {
        get {
            using(var key=Registry.CurrentUser.OpenSubKey(Run))
                return key!=null && String.Equals(key.GetValue(Name) as string,Current,StringComparison.OrdinalIgnoreCase);
        }
        set {
            using(var key=Registry.CurrentUser.CreateSubKey(Run)){
                if(value)key.SetValue(Name,Current,RegistryValueKind.String);
                else if(Enabled)key.DeleteValue(Name,false);
            }
        }
    }
}
