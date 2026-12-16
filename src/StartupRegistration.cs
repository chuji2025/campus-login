using System;
using System.IO;
using Microsoft.Win32;
namespace CampusLogin {
    public interface IStartupValueStore { string Read(); bool IsBlocked{get;} void Write(string value); void Delete(); }
    public sealed class StartupRegistration {
        private readonly IStartupValueStore store;
        public StartupRegistration(IStartupValueStore store){this.store=store;}
        public static string BuildCommand(string path){
            if(string.IsNullOrEmpty(path)||!Path.IsPathRooted(path)||path.IndexOfAny(new[]{'"','\r','\n'})>=0||!Path.GetFullPath(path).Equals(path,StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("程序路径无效，请把软件放到固定目录后再设置自启。");
            return "\""+path+"\" --startup";
        }
        public void SetEnabled(bool enabled,string path){ if(enabled) store.Write(BuildCommand(path)); else store.Delete(); }
        public bool IsEnabled(string path){return string.Equals(store.Read(),BuildCommand(path),StringComparison.OrdinalIgnoreCase)&&!store.IsBlocked;}
    }
    public sealed class RegistryStartupValueStore:IStartupValueStore {
        private const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ApprovalKey=@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
        private const string ValueName="CampusLogin";
        public string Read(){using(var key=Registry.CurrentUser.OpenSubKey(RunKey)) return key==null?null:key.GetValue(ValueName) as string;}
        public bool IsBlocked { get { using(var key=Registry.CurrentUser.OpenSubKey(ApprovalKey)) { var bytes=key==null?null:key.GetValue(ValueName) as byte[]; return bytes!=null&&bytes.Length>0&&(bytes[0]==3||bytes[0]==7); } } }
        public void Write(string value){
            using(var key=Registry.CurrentUser.CreateSubKey(RunKey)) key.SetValue(ValueName,value,RegistryValueKind.String);
            using(var key=Registry.CurrentUser.OpenSubKey(ApprovalKey,true)) if(key!=null) key.DeleteValue(ValueName,false);
        }
        public void Delete(){using(var key=Registry.CurrentUser.OpenSubKey(RunKey,true)) if(key!=null) key.DeleteValue(ValueName,false);}
    }
}
