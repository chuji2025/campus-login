using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using System.ServiceProcess;
using System.Text;
using System.Threading;
using Microsoft.Win32;
namespace CampusLogin {
    public sealed class PortalGuardInstallException:Exception { public PortalGuardInstallException(string message):base(message){} }
    public sealed class PortalGuardBackup {
        public bool Present; public int Value;
    }
    public interface IActiveProbingRegistry {
        PortalGuardBackup Read();
        void Write(int value);
        void Delete();
    }
    public sealed class ActiveProbingRegistry:IActiveProbingRegistry {
        private const string KeyPath=@"SYSTEM\CurrentControlSet\Services\NlaSvc\Parameters\Internet";
        private const string ValueName="EnableActiveProbing";
        public PortalGuardBackup Read() {
            using(var key=Registry.LocalMachine.OpenSubKey(KeyPath,false)) {
                if(key==null)return new PortalGuardBackup();
                object raw=key.GetValue(ValueName,null,RegistryValueOptions.DoNotExpandEnvironmentNames);
                if(raw==null)return new PortalGuardBackup();
                if(!(raw is int))throw new InvalidDataException("EnableActiveProbing 不是 DWORD。");
                return new PortalGuardBackup{Present=true,Value=(int)raw};
            }
        }
        public void Write(int value){using(var key=Registry.LocalMachine.CreateSubKey(KeyPath))key.SetValue(ValueName,value,RegistryValueKind.DWord);}
        public void Delete(){using(var key=Registry.LocalMachine.OpenSubKey(KeyPath,true))if(key!=null)key.DeleteValue(ValueName,false);}
    }
    public sealed class PortalGuardStateStore {
        private readonly string path;
        public PortalGuardStateStore(string path){this.path=path;}
        public string FilePath{get{return path;}}
        public PortalGuardBackup Read() {
            if(!File.Exists(path))return null;
            string text=File.ReadAllText(path,Encoding.UTF8).Trim();
            if(string.Equals(text,"absent",StringComparison.Ordinal))return new PortalGuardBackup();
            if(text.StartsWith("dword:",StringComparison.Ordinal)) {
                int value;
                if(int.TryParse(text.Substring(6),NumberStyles.Integer,CultureInfo.InvariantCulture,out value))return new PortalGuardBackup{Present=true,Value=value};
            }
            throw new InvalidDataException("portal-guard.state 格式无效。");
        }
        public void Write(PortalGuardBackup backup) {
            string directory=Path.GetDirectoryName(path);
            if(!string.IsNullOrEmpty(directory))Directory.CreateDirectory(directory);
            File.WriteAllText(path,backup.Present?"dword:"+backup.Value.ToString(CultureInfo.InvariantCulture):"absent",new UTF8Encoding(false));
        }
        public void Delete(){if(File.Exists(path))File.Delete(path);}
    }
    public interface IPortalGuardServices { bool RestartNetworkList(); }
    public sealed class PortalGuardServices:IPortalGuardServices {
        public bool RestartNetworkList() {
            bool changed=false;
            changed|=Restart("netprofm",true);
            changed|=Restart("NlaSvc",false);
            return changed;
        }
        private static bool Restart(string name,bool startIfStopped) {
            try {
                using(var service=new ServiceController(name)) {
                    if(service.Status==ServiceControllerStatus.StartPending)service.WaitForStatus(ServiceControllerStatus.Running,TimeSpan.FromSeconds(15));
                    if(service.Status==ServiceControllerStatus.StopPending)service.WaitForStatus(ServiceControllerStatus.Stopped,TimeSpan.FromSeconds(10));
                    if(service.Status==ServiceControllerStatus.Running) {
                        service.Stop();service.WaitForStatus(ServiceControllerStatus.Stopped,TimeSpan.FromSeconds(10));
                        service.Start();service.WaitForStatus(ServiceControllerStatus.Running,TimeSpan.FromSeconds(15));
                        return true;
                    }
                    if(startIfStopped&&service.Status==ServiceControllerStatus.Stopped) {
                        service.Start();service.WaitForStatus(ServiceControllerStatus.Running,TimeSpan.FromSeconds(15));
                        return true;
                    }
                    return false;
                }
            } catch(Exception) { return false; }
        }
    }
    public static class PortalGuard {
        public const string EventName="Global\\CampusLogin.PortalGuard.Release";
        public static bool Arm(IActiveProbingRegistry registry,PortalGuardStateStore store,IPortalGuardServices services,ActivityLog log) {
            log=log??ActivityLog.Disabled;
            try {
                PortalGuardBackup backup=store.Read();
                if(backup==null) { backup=registry.Read(); store.Write(backup); }
                registry.Write(0);
                bool restarted=services.RestartNetworkList();
                log.Write(ActivityEvent.PortalGuardArmed);
                log.Write(restarted?ActivityEvent.PortalGuardServiceRestarted:ActivityEvent.PortalGuardServiceRestartFailed);
                return true;
            } catch(Exception ex) { log.Failure(ActivityEvent.PortalGuardArmFailed,ex); return false; }
        }
        public static bool Restore(IActiveProbingRegistry registry,PortalGuardStateStore store,IPortalGuardServices services,ActivityLog log) {
            log=log??ActivityLog.Disabled;
            try {
                PortalGuardBackup backup=store.Read();
                if(backup==null)return true;
                if(backup.Present)registry.Write(backup.Value); else registry.Delete();
                store.Delete();
                bool restarted=services.RestartNetworkList();
                log.Write(ActivityEvent.PortalGuardRestored);
                log.Write(restarted?ActivityEvent.PortalGuardServiceRestarted:ActivityEvent.PortalGuardServiceRestartFailed);
                return true;
            } catch(Exception ex) { log.Failure(ActivityEvent.PortalGuardRestoreFailed,ex); return false; }
        }
        public static bool TrySignal(ActivityLog log){return TrySignal(EventName,log);}
        public static bool TrySignal(string eventName,ActivityLog log) {
            log=log??ActivityLog.Disabled;
            try {
                using(var handle=EventWaitHandle.OpenExisting(eventName)) {
                    handle.Set();log.Write(ActivityEvent.PortalGuardReleaseSignalled);return true;
                }
            } catch(WaitHandleCannotBeOpenedException) { return false; }
            catch(UnauthorizedAccessException) { return false; }
        }
    }
    public static class PortalGuardEvent {
        public static EventWaitHandle CreateOrOpen(string name){bool created;return CreateOrOpen(name,out created);}
        public static EventWaitHandle CreateOrOpen(string name,out bool created) {
            try {
                var existing=EventWaitHandle.OpenExisting(name);
                existing.Reset();created=false;return existing;
            } catch(WaitHandleCannotBeOpenedException) { }
            var security=new EventWaitHandleSecurity();
            security.AddAccessRule(new EventWaitHandleAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid,null),EventWaitHandleRights.Modify|EventWaitHandleRights.Synchronize,AccessControlType.Allow));
            return new EventWaitHandle(false,EventResetMode.ManualReset,name,out created,security);
        }
    }
    public sealed class PortalGuardMarker {
        private readonly string path;
        public PortalGuardMarker(string directory){path=Path.Combine(directory,"portal-guard.enabled");}
        public string ReadInstalledPath() {
            try { return File.Exists(path)?File.ReadAllText(path,Encoding.UTF8).Trim():null; }
            catch(IOException) { return null; }
            catch(UnauthorizedAccessException) { return null; }
        }
        public bool IsInstalled{get{return !string.IsNullOrEmpty(ReadInstalledPath());}}
        public void Mark(string executablePath) {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path,executablePath,new UTF8Encoding(false));
        }
        public void Clear(){if(File.Exists(path))File.Delete(path);}
        public bool NeedsInstall(bool desired,string executablePath) {
            string current=ReadInstalledPath();
            if(desired)return !string.Equals(current,executablePath,StringComparison.OrdinalIgnoreCase);
            return !string.IsNullOrEmpty(current);
        }
    }
    public static class PortalGuardPaths {
        public static string StateDirectory{get{return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),"CampusLogin");}}
        public static string StateFile{get{return Path.Combine(StateDirectory,"portal-guard.state");}}
        public static string LogDirectory{get{return Path.Combine(StateDirectory,"logs");}}
    }
    public static class PortalGuardTasks {
        public const string ArmTaskName="CampusLogin-PortalGuard-Arm";
        public const string ReleaseTaskName="CampusLogin-PortalGuard-Release";
        public static string BuildXmlRegistrationArguments(string taskName,string xmlPath) {
            if(string.IsNullOrEmpty(taskName)||taskName.IndexOfAny(new[]{'"','\r','\n'})>=0)throw new ArgumentException("任务名称无效。");
            if(string.IsNullOrEmpty(xmlPath)||xmlPath.IndexOfAny(new[]{'"','\r','\n'})>=0)throw new ArgumentException("任务 XML 路径无效。");
            return "/Create /TN \""+taskName+"\" /XML \""+xmlPath+"\" /F";
        }
        public static string BuildBootTask(string executablePath) {
            ValidateExecutablePath(executablePath);
            return TaskXml("CampusLogin：开机时临时关闭 Windows 联网主动探测，避免自动打开浏览器登录页。",
                "<BootTrigger><Enabled>true</Enabled><Delay>PT5S</Delay></BootTrigger>",executablePath,"--portal-guard-arm","PT2M");
        }
        public static string BuildLogonTask(string executablePath) {
            ValidateExecutablePath(executablePath);
            return TaskXml("CampusLogin：登录后恢复 Windows 联网主动探测设置。",
                "<LogonTrigger><Enabled>true</Enabled><Delay>PT0S</Delay></LogonTrigger>",executablePath,"--portal-guard-release","PT3M");
        }
        private static string TaskXml(string description,string trigger,string executablePath,string arguments,string timeLimit) {
            return "<?xml version=\"1.0\" encoding=\"UTF-16\"?>"+
                "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">"+
                "<RegistrationInfo><Description>"+XmlEscape(description)+"</Description></RegistrationInfo>"+
                "<Triggers>"+trigger+"</Triggers>"+
                "<Principals><Principal id=\"Author\"><UserId>S-1-5-18</UserId><LogonType>ServiceAccount</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>"+
                "<Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><AllowHardTerminate>true</AllowHardTerminate><StartWhenAvailable>true</StartWhenAvailable><RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable><IdleSettings><StopOnIdleEnd>false</StopOnIdleEnd><RestartOnIdle>false</RestartOnIdle></IdleSettings><AllowStartOnDemand>true</AllowStartOnDemand><Enabled>true</Enabled><Hidden>false</Hidden><RunOnlyIfIdle>false</RunOnlyIfIdle><WakeToRun>false</WakeToRun><ExecutionTimeLimit>"+timeLimit+"</ExecutionTimeLimit><Priority>7</Priority></Settings>"+
                "<Actions Context=\"Author\"><Exec><Command>"+XmlEscape(executablePath)+"</Command><Arguments>"+XmlEscape(arguments)+"</Arguments></Exec></Actions>"+
                "</Task>";
        }
        public static void ValidateExecutablePath(string executablePath) {
            if(string.IsNullOrEmpty(executablePath)||!Path.IsPathRooted(executablePath)||executablePath.IndexOfAny(new[]{'"','\r','\n'})>=0||!Path.GetFullPath(executablePath).Equals(executablePath,StringComparison.OrdinalIgnoreCase))throw new ArgumentException("程序路径无效。");
            if(!File.Exists(executablePath))throw new ArgumentException("程序文件不存在。");
        }
        public static string XmlEscape(string value) {
            if(value==null)return "";
            return value.Replace("&","&amp;").Replace("<","&lt;").Replace(">","&gt;").Replace("\"","&quot;").Replace("'","&apos;");
        }
    }
    public static class PortalGuardInstaller {
        public static bool Install(string executablePath,ActivityLog log) {
            log=log??ActivityLog.Disabled;
            string armXmlFile=null,releaseXmlFile=null;
            try {
                PortalGuardTasks.ValidateExecutablePath(executablePath);
                string armError,releaseError;
                armXmlFile=WriteXmlFile("arm",PortalGuardTasks.BuildBootTask(executablePath));
                releaseXmlFile=WriteXmlFile("release",PortalGuardTasks.BuildLogonTask(executablePath));
                if(!CreateTask(PortalGuardTasks.BuildXmlRegistrationArguments(PortalGuardTasks.ArmTaskName,armXmlFile),out armError)) { PortalGuardDiagnostics.Write("arm",armError);throw new PortalGuardInstallException("无法创建开机抑制任务："+armError); }
                if(!VerifyTask(PortalGuardTasks.ArmTaskName,out armError)) { PortalGuardDiagnostics.Write("arm-verify",armError);throw new PortalGuardInstallException("开机抑制任务创建后校验失败："+armError); }
                if(!CreateTask(PortalGuardTasks.BuildXmlRegistrationArguments(PortalGuardTasks.ReleaseTaskName,releaseXmlFile),out releaseError)) { DeleteTaskIfPresent(PortalGuardTasks.ArmTaskName); PortalGuardDiagnostics.Write("release",releaseError);throw new PortalGuardInstallException("无法创建登录恢复任务："+releaseError); }
                if(!VerifyTask(PortalGuardTasks.ReleaseTaskName,out releaseError)) { DeleteTaskIfPresent(PortalGuardTasks.ArmTaskName); DeleteTaskIfPresent(PortalGuardTasks.ReleaseTaskName); PortalGuardDiagnostics.Write("release-verify",releaseError);throw new PortalGuardInstallException("登录恢复任务创建后校验失败："+releaseError); }
                log.Write(ActivityEvent.PortalGuardTasksInstalled);
                return true;
            } catch(Exception ex) { log.Failure(ActivityEvent.PortalGuardInstallFailed,ex); PortalGuardDiagnostics.Write("install",ex.GetType().Name+": "+ex.Message); return false; }
            finally { DeleteXmlFile(armXmlFile); DeleteXmlFile(releaseXmlFile); }
        }
        public static bool Uninstall(ActivityLog log) {
            log=log??ActivityLog.Disabled;
            try {
                bool ok=true;
                ok&=DeleteTaskIfPresent(PortalGuardTasks.ArmTaskName);
                ok&=DeleteTaskIfPresent(PortalGuardTasks.ReleaseTaskName);
                bool restored=PortalGuard.Restore(new ActiveProbingRegistry(),new PortalGuardStateStore(PortalGuardPaths.StateFile),new PortalGuardServices(),log);
                if(ok)log.Write(ActivityEvent.PortalGuardTasksRemoved);
                return ok&&restored;
            } catch(Exception ex) { log.Failure(ActivityEvent.PortalGuardUninstallFailed,ex); PortalGuardDiagnostics.Write("uninstall",ex.GetType().Name+": "+ex.Message); return false; }
        }
        private static string WriteXmlFile(string stage,string content) {
            string path=Path.Combine(Path.GetTempPath(),"campuslogin-guard-"+stage+"-"+Guid.NewGuid().ToString("N")+".xml");
            File.WriteAllText(path,content,Encoding.Unicode);
            return path;
        }
        private static void DeleteXmlFile(string path) {
            if(string.IsNullOrEmpty(path))return;
            try { if(File.Exists(path))File.Delete(path); } catch(Exception) { }
        }
        private static bool VerifyTask(string taskName,out string error) {
            error="";
            if(RunSchtasks("/Query /TN \""+taskName+"\" /FO LIST",out error))return true;
            if(string.IsNullOrEmpty(error))error="任务计划程序中未找到已创建的任务。";
            return false;
        }
        private static bool CreateTask(string arguments,out string error) {
            error="";
            try {
                return RunSchtasks(arguments,out error);
            } catch(Exception ex) { error=ex.GetType().Name+": "+ex.Message; return false; }
        }
        private static bool DeleteTaskIfPresent(string taskName) {
            string ignored;
            if(RunSchtasks("/Delete /TN \""+taskName+"\" /F",out ignored))return true;
            return !RunSchtasks("/Query /TN \""+taskName+"\"",out ignored);
        }
        private static bool RunSchtasks(string arguments) {string ignored;return RunSchtasks(arguments,out ignored);}
        private static bool RunSchtasks(string arguments,out string error) {
            error="";
            try {
                var start=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"schtasks.exe"),arguments){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
                using(var process=Process.Start(start)) {
                    if(process==null)return false;
                    string stdout=process.StandardOutput.ReadToEnd(),stderr=process.StandardError.ReadToEnd();
                    if(!process.WaitForExit(30000)) { try{process.Kill();}catch(Exception){} error="schtasks 超时";return false; }
                    if(process.ExitCode!=0)error=(stderr+" "+stdout).Trim();
                    return process.ExitCode==0;
                }
            } catch(Exception ex) { error=ex.GetType().Name+": "+ex.Message; return false; }
        }
    }
    public static class PortalGuardDiagnostics {
        public static void Write(string stage,string detail) {
            try {
                Directory.CreateDirectory(PortalGuardPaths.LogDirectory);
                File.WriteAllText(Path.Combine(PortalGuardPaths.LogDirectory,"portal-guard-error.txt"),DateTimeOffset.Now.ToString("o",CultureInfo.InvariantCulture)+" "+stage+": "+detail,new UTF8Encoding(false));
            } catch(Exception) { }
        }
    }
    public static class PortalGuardLauncher {
        public static bool Install(string executablePath,ActivityLog log) {
            return Run(executablePath,"--portal-guard-install \""+executablePath+"\"",log);
        }
        public static bool Uninstall(string executablePath,ActivityLog log){return Run(executablePath,"--portal-guard-uninstall",log);}
        internal static bool RestoreNow(ActivityLog log){return Run(System.Windows.Forms.Application.ExecutablePath,"--portal-guard-restore-now",log);}
        private static bool Run(string executablePath,string arguments,ActivityLog log) {
            log=log??ActivityLog.Disabled;
            try {
                var start=new ProcessStartInfo(executablePath,arguments){UseShellExecute=true,Verb="runas"};
                using(var process=Process.Start(start)) {
                    if(process==null)return false;
                    if(!process.WaitForExit(120000)) { try{process.Kill();}catch(Exception){} return false; }
                    return process.ExitCode==0;
                }
            } catch(Exception ex) { log.Failure(ActivityEvent.PortalGuardInstallFailed,ex); return false; }
        }
    }
    public static class PortalGuardCli {
        private const string MutexName="Global\\CampusLogin.PortalGuard";
        public static bool TryRun(string[] args) {
            if(args==null)return false;
            if(Has(args,"--portal-guard-arm")){Environment.ExitCode=RunArm();return true;}
            if(Has(args,"--portal-guard-release")){Environment.ExitCode=RunRelease();return true;}
            if(Has(args,"--portal-guard-install")){Environment.ExitCode=RunInstall(args);return true;}
            if(Has(args,"--portal-guard-uninstall")){Environment.ExitCode=RunUninstall();return true;}
            if(Has(args,"--portal-guard-restore-now")){Environment.ExitCode=RunRestoreNow();return true;}
            return false;
        }
        private static bool Has(string[] args,string value){return Array.IndexOf(args,value)>=0;}
        private static ActivityLog GuardLog(){return new ActivityLog(PortalGuardPaths.LogDirectory,"portal-guard");}
        private static int RunArm() {
            ActivityLog log=GuardLog();int code=1;
            try {
                log.Write(ActivityEvent.ProcessStarted);
                WithMutex(delegate{
                    code=PortalGuard.Arm(new ActiveProbingRegistry(),new PortalGuardStateStore(PortalGuardPaths.StateFile),new PortalGuardServices(),log)?0:1;
                });
            } catch(Exception ex) { log.Failure(ActivityEvent.PortalGuardArmFailed,ex); PortalGuardDiagnostics.Write("arm-run",ex.GetType().Name+": "+ex.Message); code=1; }
            finally { log.Write(ActivityEvent.ProcessExited); }
            return code;
        }
        private static int RunRelease() {
            ActivityLog log=GuardLog();int code=1;
            try {
                log.Write(ActivityEvent.ProcessStarted);
                var store=new PortalGuardStateStore(PortalGuardPaths.StateFile);
                if(store.Read()==null){code=0;return code;}
                bool signaled=false;
                using(var handle=PortalGuardEvent.CreateOrOpen(PortalGuard.EventName)){signaled=handle.WaitOne(120000);}
                if(!signaled)log.Write(ActivityEvent.PortalGuardReleaseTimedOut);
                WithMutex(delegate{
                    code=PortalGuard.Restore(new ActiveProbingRegistry(),store,new PortalGuardServices(),log)?0:1;
                });
            } catch(Exception ex) { log.Failure(ActivityEvent.PortalGuardRestoreFailed,ex); PortalGuardDiagnostics.Write("release-run",ex.GetType().Name+": "+ex.Message); code=1; }
            finally { log.Write(ActivityEvent.ProcessExited); }
            return code;
        }
        private static int RunInstall(string[] args) {
            ActivityLog log=GuardLog();int code=1;
            try {
                log.Write(ActivityEvent.ProcessStarted);
                int index=Array.IndexOf(args,"--portal-guard-install");
                string executable=index+1<args.Length?args[index+1]:null;
                code=PortalGuardInstaller.Install(executable,log)?0:1;
            } catch(Exception ex) { log.Failure(ActivityEvent.PortalGuardInstallFailed,ex); PortalGuardDiagnostics.Write("install-run",ex.GetType().Name+": "+ex.Message); code=1; }
            finally { log.Write(ActivityEvent.ProcessExited); }
            return code;
        }
        private static int RunUninstall() {
            ActivityLog log=GuardLog();int code=1;
            try {
                log.Write(ActivityEvent.ProcessStarted);
                code=PortalGuardInstaller.Uninstall(log)?0:1;
            } catch(Exception ex) { log.Failure(ActivityEvent.PortalGuardUninstallFailed,ex); PortalGuardDiagnostics.Write("uninstall-run",ex.GetType().Name+": "+ex.Message); code=1; }
            finally { log.Write(ActivityEvent.ProcessExited); }
            return code;
        }
        private static int RunRestoreNow() {
            ActivityLog log=GuardLog();int code=1;
            try {
                log.Write(ActivityEvent.ProcessStarted);
                WithMutex(delegate{
                    code=PortalGuard.Restore(new ActiveProbingRegistry(),new PortalGuardStateStore(PortalGuardPaths.StateFile),new PortalGuardServices(),log)?0:1;
                });
            } catch(Exception ex) { log.Failure(ActivityEvent.PortalGuardRestoreFailed,ex); PortalGuardDiagnostics.Write("restore-now",ex.GetType().Name+": "+ex.Message); code=1; }
            finally { log.Write(ActivityEvent.ProcessExited); }
            return code;
        }
        private static void WithMutex(Action action) {
            using(var mutex=new Mutex(false,MutexName)) {
                bool owned=false;
                try {
                    try { owned=mutex.WaitOne(30000); } catch(AbandonedMutexException) { owned=true; }
                    if(!owned)throw new System.TimeoutException("等待 PortalGuard 互斥量超时。");
                    action();
                } finally { if(owned){try{mutex.ReleaseMutex();}catch(Exception){}} }
            }
        }
    }
}
