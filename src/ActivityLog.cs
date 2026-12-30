using System;
using System.IO;
using System.Text;
using System.Globalization;
namespace CampusLogin {
    public enum ActivityEvent {
        ProcessStarted, PrimaryInstance, ExistingInstanceSignalled, MessageLoopStarted, ProcessExited,
        ConfigurationLoaded, ConfigurationMissing, ConfigurationFailed, StartupEnabled, StartupDisabled,
        AutomaticLoginScheduled, AutomaticLoginStarted, ManualLoginStarted, LoginFailed,
        FindingNetwork, WaitingForNetwork, NetworkSelected, NetworkUnavailable,
        ProbeStarted, ProbeOnline, ProbeOffline, AuthenticationStarted, AuthenticationResponse,
        AuthenticationFailed, RetryWaiting, VerificationWaiting, HotspotStarted, HotspotSucceeded, HotspotFailed,
        AutomaticExit, WindowRevealed, WindowClosing, UiUnhandledException, FatalException, HotspotWaiting, DuplicateStartupIgnored, HotspotDelayWaiting,
        PortalGuardArmed, PortalGuardRestored, PortalGuardArmFailed, PortalGuardRestoreFailed, PortalGuardServiceRestarted,
        PortalGuardServiceRestartFailed, PortalGuardReleaseSignalled, PortalGuardReleaseTimedOut, PortalGuardTasksInstalled,
        PortalGuardTasksRemoved, PortalGuardInstallFailed, PortalGuardUninstallFailed, PortalGuardFallbackRestore,
        PowerEthernetWatcherStarted, PowerEthernetWatcherStopped, PowerEthernetWatchTickFailed,
        PowerEthernetAttemptStarted, PowerEthernetBackoff, PowerEthernetHalted, PowerEthernetPollSkipped,
        PowerEthernetConditionChanged, PowerEthernetSkipped, PowerEthernetConditionsUnmet,
        PowerEthernetCheckFinished, PowerEthernetTaskInstalled, PowerEthernetTaskRemoved,
        PowerEthernetTaskInstallFailed, PowerEthernetTaskUninstallFailed
    }
    public sealed class ActivityLog {
        public static readonly ActivityLog Disabled = new ActivityLog(null, false);
        private readonly string directory, name, session=Guid.NewGuid().ToString("N").Substring(0,8);
        private readonly object gate=new object();
        public ActivityLog(string directory, bool startup) : this(directory, startup ? "startup" : "manual") { }
        public ActivityLog(string directory, string name) { this.directory=directory;this.name=name; }
        public void Write(ActivityEvent stage) { Append(stage.ToString()); }
        public void Result(LoginState state) { Append("Result="+state); }
        public void WindowMode(StartupWindowMode mode) { Append("WindowMode="+mode); }
        public void HotspotDelay(int seconds) { Append("HotspotDelaySeconds="+seconds.ToString(CultureInfo.InvariantCulture)); }
        public void PowerEthernet(bool onPower,bool ethernetUp) { Append("PowerEthernetState Power="+(onPower?"Connected":"Disconnected")+" Ethernet="+(ethernetUp?"Connected":"Disconnected")); }
        public void PowerEthernetBackoff(int seconds) { Append("PowerEthernetBackoffSeconds="+seconds.ToString(CultureInfo.InvariantCulture)); }
        public void PowerEthernetOnline() { Append("PowerEthernetOnline"); }
        public void PowerEthernetTrigger(string trigger) { Append("PowerEthernetTrigger="+(trigger??"unknown")); }
        public void Failure(ActivityEvent stage, Exception exception) { Append(stage+" ErrorType="+(exception==null?"Unknown":exception.GetType().Name)); }
        public void Hotspot(HotspotReason reason,int? hresult=null) { Append("HotspotReason="+reason+(hresult.HasValue?" HResult=0x"+hresult.Value.ToString("X8",CultureInfo.InvariantCulture):"")); }
        private void Append(string entry) {
            if(string.IsNullOrEmpty(directory))return;
            // Accept only typed stages/results and exception type names, never messages or URLs.
            // Logging is best effort and must not prevent login when the profile is unwritable.
            try { lock(gate) {
                Directory.CreateDirectory(directory);
                string path=Path.Combine(directory,name+".log");
                if(File.Exists(path)&&new FileInfo(path).Length>=65536) {
                    string previous=Path.Combine(directory,name+".previous.log");
                    if(File.Exists(previous))File.Delete(previous);
                    File.Move(path,previous);
                }
                string line=DateTimeOffset.Now.ToString("o",CultureInfo.InvariantCulture)+" Build=1.0.8.0 Session="+session+" "+entry+Environment.NewLine;
                File.AppendAllText(path,line,new UTF8Encoding(false));
            } } catch(Exception) { }
        }
    }
}
