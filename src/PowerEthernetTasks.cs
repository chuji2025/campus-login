using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;

namespace CampusLogin {
    /// <summary>
    /// Per-user Task Scheduler registration. Windows itself starts one short-lived
    /// CampusLogin process when AC power or the wired network changes, so the app
    /// never stays resident in the background.
    /// </summary>
    public static class PowerEthernetTasks {
        public const string TaskName="CampusLogin-PowerEthernet-Auto";
        public const string CheckArgument="--power-ethernet-check";

        public static string BuildTaskXml(string executablePath,string userSid) {
            ValidateExecutablePath(executablePath);
            if(string.IsNullOrEmpty(userSid)||userSid.IndexOfAny(new[]{'"','<','>','\r','\n'})>=0)throw new ArgumentException("当前 Windows 用户标识无效。");
            string power=EventSubscription("System","Microsoft-Windows-Kernel-Power",105);
            string network=EventSubscription("Microsoft-Windows-NetworkProfile/Operational","Microsoft-Windows-NetworkProfile",10000);
            return "<?xml version=\"1.0\" encoding=\"UTF-16\"?>"+
                "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">"+
                "<RegistrationInfo><Description>CampusLogin：接通电源或网络连接变化时启动一次短时检测；条件不满足则不进行网络探测。</Description></RegistrationInfo>"+
                "<Triggers>"+
                "<EventTrigger><Enabled>true</Enabled><Subscription>"+Escape(power)+"</Subscription></EventTrigger>"+
                "<EventTrigger><Enabled>true</Enabled><Subscription>"+Escape(network)+"</Subscription></EventTrigger>"+
                "</Triggers>"+
                "<Principals><Principal id=\"Author\"><UserId>"+Escape(userSid)+"</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>"+
                "<Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><AllowHardTerminate>true</AllowHardTerminate><StartWhenAvailable>false</StartWhenAvailable><RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable><IdleSettings><StopOnIdleEnd>false</StopOnIdleEnd><RestartOnIdle>false</RestartOnIdle></IdleSettings><AllowStartOnDemand>true</AllowStartOnDemand><Enabled>true</Enabled><Hidden>false</Hidden><RunOnlyIfIdle>false</RunOnlyIfIdle><WakeToRun>false</WakeToRun><ExecutionTimeLimit>PT5M</ExecutionTimeLimit><Priority>7</Priority><RestartOnFailure><Interval>PT1M</Interval><Count>2</Count></RestartOnFailure></Settings>"+
                "<Actions Context=\"Author\"><Exec><Command>"+Escape(executablePath)+"</Command><Arguments>"+Escape(CheckArgument)+"</Arguments></Exec></Actions>"+
                "</Task>";
        }
        public static string EventSubscription(string logName,string provider,int eventId) {
            return "<QueryList><Query Id=\"0\" Path=\""+logName+"\"><Select Path=\""+logName+"\">*[System[Provider[@Name='"+provider+"'] and EventID="+eventId.ToString(CultureInfo.InvariantCulture)+"]]</Select></Query></QueryList>";
        }
        public static string CurrentUserSid() {
            using(var identity=WindowsIdentity.GetCurrent()) return identity.User.Value;
        }
        public static void ValidateExecutablePath(string executablePath) {
            if(string.IsNullOrEmpty(executablePath)||!Path.IsPathRooted(executablePath)||executablePath.IndexOfAny(new[]{'"','\r','\n'})>=0||!Path.GetFullPath(executablePath).Equals(executablePath,StringComparison.OrdinalIgnoreCase))throw new ArgumentException("程序路径无效。");
        }
        public static string Escape(string value) {
            if(value==null)return "";
            return value.Replace("&","&amp;").Replace("<","&lt;").Replace(">","&gt;").Replace("\"","&quot;").Replace("'","&apos;");
        }
    }

    public sealed class PowerEthernetTaskMarker {
        private readonly string path;
        public PowerEthernetTaskMarker(string directory){path=Path.Combine(directory,"power-ethernet.enabled");}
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

    public interface IPowerEthernetTaskService {
        bool Install(string executablePath,out string error);
        bool Remove(out string error);
    }

    public sealed class WindowsPowerEthernetTaskService:IPowerEthernetTaskService {
        public bool Install(string executablePath,out string error) {
            error="";
            string xmlFile=null;
            try {
                string userId=PowerEthernetTasks.CurrentUserSid();
                xmlFile=WriteXmlFile(PowerEthernetTasks.BuildTaskXml(executablePath,userId));
                string arguments="/Create /TN \""+PowerEthernetTasks.TaskName+"\" /XML \""+xmlFile+"\" /F";
                if(!RunSchtasks(arguments,out error))return false;
                if(!RunSchtasks("/Query /TN \""+PowerEthernetTasks.TaskName+"\" /FO LIST",out error)) {
                    RunSchtasks("/Delete /TN \""+PowerEthernetTasks.TaskName+"\" /F",out error);
                    return false;
                }
                return true;
            } catch(Exception ex) { error=ex.GetType().Name+": "+ex.Message; return false; }
            finally { DeleteXmlFile(xmlFile); }
        }
        public bool Remove(out string error) {
            error="";
            try {
                if(RunSchtasks("/Delete /TN \""+PowerEthernetTasks.TaskName+"\" /F",out error))return true;
                return !RunSchtasks("/Query /TN \""+PowerEthernetTasks.TaskName+"\"",out error);
            } catch(Exception ex) { error=ex.GetType().Name+": "+ex.Message; return false; }
        }
        private static string WriteXmlFile(string content) {
            string path=Path.Combine(Path.GetTempPath(),"campuslogin-power-ethernet-"+Guid.NewGuid().ToString("N")+".xml");
            File.WriteAllText(path,content,Encoding.Unicode);
            return path;
        }
        private static void DeleteXmlFile(string path) {
            if(string.IsNullOrEmpty(path))return;
            try { if(File.Exists(path))File.Delete(path); } catch(Exception) { }
        }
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

    public sealed class PowerEthernetTaskRegistration {
        private readonly PowerEthernetTaskMarker marker;
        private readonly IPowerEthernetTaskService service;
        public PowerEthernetTaskRegistration(string directory):this(directory,new WindowsPowerEthernetTaskService()) { }
        public PowerEthernetTaskRegistration(string directory,IPowerEthernetTaskService service) {
            marker=new PowerEthernetTaskMarker(directory);this.service=service;
        }
        public bool IsInstalled{get{return marker.IsInstalled;}}
        public bool NeedsInstall(bool desired,string executablePath){return marker.NeedsInstall(desired,executablePath);}
        public bool Install(string executablePath,out string error) {
            if(!service.Install(executablePath,out error))return false;
            marker.Mark(executablePath);return true;
        }
        public bool Uninstall(out string error) {
            if(!service.Remove(out error))return false;
            marker.Clear();return true;
        }
    }

    public static class PowerEthernetOneShot {
        /// <summary>
        /// Runs one bounded automatic attempt. Returns 0 when nothing needs a retry,
        /// and 2 on a temporary failure so Task Scheduler can retry at 1-minute intervals.
        /// </summary>
        public static int Run(LoginSettings settings,IConnectionStateSource state,PowerEthernetEventStateStore stateStore,LoginCoordinator coordinator,ActivityLog log,string trigger,bool startup,int stabilityMilliseconds=5000,int pollMilliseconds=1000) {
            log=log??ActivityLog.Disabled;
            if(settings==null||!settings.AutoConnectOnPowerAndEthernet) { log.Write(ActivityEvent.PowerEthernetSkipped); return 0; }
            log.PowerEthernetTrigger(trigger);
            var previous=stateStore==null?null:stateStore.Read();
            bool power=ReadPower(state),ethernet=ReadEthernet(state);
            log.PowerEthernet(power,ethernet);
            if(!(power&&ethernet)) {
                if(stateStore!=null)stateStore.Clear();
                log.Write(ActivityEvent.PowerEthernetConditionsUnmet);
                log.Write(ActivityEvent.PowerEthernetSkipped);
                return 0;
            }
            if(PowerEthernetEventPolicy.ShouldAttempt(power,ethernet,previous)==false) {
                log.Write(ActivityEvent.PowerEthernetSkipped);
                return 0;
            }
            int waited=0,step=Math.Max(1,pollMilliseconds);
            while(true) {
                power=ReadPower(state);ethernet=ReadEthernet(state);
                if(!(power&&ethernet)) {
                    if(stateStore!=null)stateStore.Clear();
                    log.PowerEthernet(power,ethernet);
                    log.Write(ActivityEvent.PowerEthernetConditionsUnmet);
                    log.Write(ActivityEvent.PowerEthernetSkipped);
                    return 0;
                }
                if(waited>=stabilityMilliseconds)break;
                Thread.Sleep(step);
                waited+=step;
            }
            log.Write(ActivityEvent.PowerEthernetAttemptStarted);
            LoginResult result;
            try { result=coordinator.RunAsync(settings,startup,null,CancellationToken.None).GetAwaiter().GetResult(); }
            catch(Exception ex) { log.Failure(ActivityEvent.PowerEthernetWatchTickFailed,ex); if(stateStore!=null)stateStore.Write(PowerEthernetEventPolicy.AfterResult(previous,LoginState.TemporaryFailure)); log.Result(LoginState.TemporaryFailure); return 2; }
            log.Result(result.State);
            if(stateStore!=null)stateStore.Write(PowerEthernetEventPolicy.AfterResult(previous,result.State));
            if(result.State==LoginState.Online) {
                PortalGuard.TrySignal(log);
                log.PowerEthernetOnline();
                log.Write(ActivityEvent.PowerEthernetCheckFinished);
                return 0;
            }
            if(result.State==LoginState.InvalidCredentials||result.State==LoginState.Rejected) {
                log.Write(ActivityEvent.PowerEthernetHalted);
                log.Write(ActivityEvent.PowerEthernetCheckFinished);
                return 0;
            }
            log.Write(ActivityEvent.PowerEthernetCheckFinished);
            if(result.State==LoginState.Cancelled)return 0;
            return 2;
        }
        private static bool ReadPower(IConnectionStateSource state){try{return state.IsPowerConnected();}catch(Exception){return false;}}
        private static bool ReadEthernet(IConnectionStateSource state){try{return state.IsWiredEthernetConnected();}catch(Exception){return false;}}
    }

    public static class PowerEthernetCheckCli {
        public const string MutexName="Local\\CampusLogin.PowerEthernetCheck";
        public static bool TryRun(string[] args) {
            if(args==null)return false;
            // --startup 由 MainForm 走隐藏窗口路径，这样单实例机制、配置加载和日志行为与
            // 旧版开机自启保持一致；只有计划任务传入的 --power-ethernet-check 才走本一次
            // 性检测入口。
            if(Array.IndexOf(args,PowerEthernetTasks.CheckArgument)<0)return false;
            bool startup=Array.IndexOf(args,"--startup")>=0;
            int code=1;
            ActivityLog log=ActivityLog.Disabled;
            try {
                string data=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                string directory=Path.Combine(data,"CampusLogin");
                log=new ActivityLog(Path.Combine(directory,"logs"),"power-ethernet");
                log.Write(ActivityEvent.ProcessStarted);
                using(var checkMutex=new Mutex(false,MutexName)) {
                    bool owned=false;
                    try {
                        try { owned=checkMutex.WaitOne(0); } catch(AbandonedMutexException) { owned=true; }
                        if(!owned) { log.Write(ActivityEvent.PowerEthernetSkipped); return true; }
                        var store=new ConfigurationStore(directory);
                        var profile=CampusProfile.Default;
                        var settings=store.Load();
                        var coordinator=new LoginCoordinator(profile,new NetworkEnvironment(profile),new NetworkTransport(),new NetworkTransport.RealWaiter(),new HotspotService(new PowerShellHotspotRunner(),log),log);
                        PrintDiagnostics(log,settings,new WindowsConnectionStateSource(),startup);
                        code=PowerEthernetOneShot.Run(settings,new WindowsConnectionStateSource(),new PowerEthernetEventStateStore(Path.Combine(directory,"power-ethernet.state")),coordinator,log,startup?"startup":"power-network-event",startup);
                    } finally { if(owned){try{checkMutex.ReleaseMutex();}catch(Exception){}} }
                }
                return true;
            } catch(Exception ex) {
                if(log!=null)log.Failure(ActivityEvent.PowerEthernetWatchTickFailed,ex);
                code=1;
                return true;
            } finally { log.Write(ActivityEvent.ProcessExited); Environment.ExitCode=code; }
        }
        private static void PrintDiagnostics(ActivityLog log,LoginSettings settings,IConnectionStateSource state,bool startup) {
            try {
                bool power=state.IsPowerConnected(),ethernet=state.IsWiredEthernetConnected();
                log.PowerEthernet(power,ethernet);
            } catch(Exception) { }
        }
    }
}
