using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
namespace CampusLogin.Tests {
    public static class PowerEthernetAutoLoginTests {
        private sealed class FakeConnectionState:IConnectionStateSource {
            public bool Power,Ethernet;
            public bool IsPowerConnected(){return Power;}
            public bool IsWiredEthernetConnected(){return Ethernet;}
        }
        private sealed class FakePowerTasks:IPowerEthernetTaskService {
            public int Installs,Removes; public bool FailInstall; public bool FailRemove=false;
            public bool Install(string executablePath,out string error){Installs++;error=FailInstall?"denied":"";return !FailInstall;}
            public bool Remove(out string error){Removes++;error=FailRemove?"denied":"";return !FailRemove;}
        }
        private sealed class FakePresenter:IPowerEthernetTaskPresenter {
            public int Calls; public string Last;
            public void Show(string message){Calls++;Last=message;}
        }
        private sealed class CountingTransport:ILoginTransport {
            public int Probes,Logins;
            public Task<bool> IsOnlineAsync(IPAddress ip,CancellationToken ct){Probes++;ct.ThrowIfCancellationRequested();return Task.FromResult(Probes>1);}
            public Task<TransportReply> LoginAsync(Uri uri,IPAddress ip,CancellationToken ct){Logins++;ct.ThrowIfCancellationRequested();return Task.FromResult(new TransportReply{StatusCode=200,Body="{\"result\":1}"});}
        }
        private static string MakeDir(string prefix){string dir=Path.Combine(Path.GetTempPath(),prefix+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);return dir;}
        private static void PumpUntil(Func<bool> condition,int milliseconds=3000){var watch=Stopwatch.StartNew();while(!condition()&&watch.ElapsedMilliseconds<milliseconds){Application.DoEvents();Thread.Sleep(5);}Check.True(condition());}
        private static MainForm CreateForm(string dir,bool automatic,IConnectionStateSource state,ILoginTransport transport,Action<FakePowerTasks> configure=null,FakePresenter presenter=null,int stability=10) {
            var store=new ConfigurationStore(dir,new TestProtector());
            var tasks=new FakePowerTasks();if(configure!=null)configure(tasks);
            var form=new MainForm(store,new StartupRegistration(new MemoryStartupStore()),new LoginCoordinator(CampusProfile.Default,new FakeNetwork(),transport,new FakeWaiter(),new FakeHotspot()),automatic,ActivityLog.Disabled,state,tasks,presenter,()=>0,new PowerEthernetStartupDelay(stability));
            return form;
        }
        private static MainForm CreateFormWithFake(ConfigurationStore store,bool automatic,IConnectionStateSource state,ILoginTransport transport,FakePowerTasks tasks=null) {
            return new MainForm(store,new StartupRegistration(new MemoryStartupStore()),new LoginCoordinator(CampusProfile.Default,new FakeNetwork(),transport,new FakeWaiter(),new FakeHotspot()),automatic,ActivityLog.Disabled,state,tasks??new FakePowerTasks(),new FakePresenter(),()=>0,new PowerEthernetStartupDelay(10));
        }
        private static void Save(ConfigurationStore store,bool feature=true){store.Save(new LoginSettings{StudentId="test",Password="pw",Carrier=Carrier.Campus,WindowMode=StartupWindowMode.Silent,AutoConnectOnPowerAndEthernet=feature,EnableHotspot=false});}

        [Test("power-ethernet")] public static void EventPolicySkipsWhenConditionsUnmet() {
            Check.True(!PowerEthernetEventPolicy.ShouldAttempt(false,true,null));
            Check.True(!PowerEthernetEventPolicy.ShouldAttempt(true,false,null));
            Check.True(!PowerEthernetEventPolicy.ShouldAttempt(false,false,new PowerEthernetEventState()));
            Check.True(PowerEthernetEventPolicy.ShouldAttempt(true,true,null));
            Check.True(PowerEthernetEventPolicy.ShouldAttempt(true,true,new PowerEthernetEventState{Failures=2}));
        }
        [Test("power-ethernet")] public static void EventPolicySkipsOnlineAndHaltedUntilStateCleared() {
            Check.True(!PowerEthernetEventPolicy.ShouldAttempt(true,true,new PowerEthernetEventState{Online=true}));
            Check.True(!PowerEthernetEventPolicy.ShouldAttempt(true,true,new PowerEthernetEventState{Halted=true}));
            Check.True(PowerEthernetEventPolicy.ShouldAttempt(true,true,new PowerEthernetEventState()));
        }
        [Test("power-ethernet")] public static void EventPolicyRecordsResultAndFailureCount() {
            var failures=PowerEthernetEventPolicy.AfterResult(null,LoginState.TemporaryFailure);
            Check.Equal(1,failures.Failures);Check.True(!failures.Online);Check.True(!failures.Halted);
            var more=PowerEthernetEventPolicy.AfterResult(failures,LoginState.MissingNetwork);
            Check.Equal(2,more.Failures);
            var online=PowerEthernetEventPolicy.AfterResult(more,LoginState.Online);
            Check.True(online.Online);Check.Equal(0,online.Failures);
            var halted=PowerEthernetEventPolicy.AfterResult(more,LoginState.InvalidCredentials);
            Check.True(halted.Halted);Check.Equal(0,halted.Failures);
            var cancelled=PowerEthernetEventPolicy.AfterResult(more,LoginState.Cancelled);
            Check.Equal(2,cancelled.Failures);
        }
        [Test("power-ethernet")] public static void EventStateRoundTripsAndClears() {
            string dir=MakeDir("campus-event-state-");
            try {
                var store=new PowerEthernetEventStateStore(Path.Combine(dir,"nested","power-ethernet.state"));
                Check.True(store.Read()==null);
                store.Write(new PowerEthernetEventState{Online=true,Halted=false,Failures=0});
                var loaded=store.Read();Check.True(loaded.Online);Check.True(!loaded.Halted);Check.Equal(0,loaded.Failures);
                store.Write(new PowerEthernetEventState{Halted=true,Failures=3});
                loaded=store.Read();Check.True(!loaded.Online);Check.True(loaded.Halted);Check.Equal(3,loaded.Failures);
                store.Clear();Check.True(store.Read()==null);Check.True(!File.Exists(Path.Combine(dir,"nested","power-ethernet.state")));
            } finally {if(Directory.Exists(dir))Directory.Delete(dir,true);}
        }
        [Test("power-ethernet")] public static void TaskXmlCarriesEventTriggersAndNeverStartsOnBatteriesRestriction() {
            string path=@"C:\Program Files\CampusLogin\CampusLogin.exe";
            string xml=PowerEthernetTasks.BuildTaskXml(path,"S-1-5-21-1-2-3-1001");
            Check.True(xml.Contains("Microsoft-Windows-Kernel-Power"));
            Check.True(xml.Contains("EventID=105"));
            Check.True(xml.Contains("EventID=105]]&lt;/Select&gt;"));
            Check.True(!xml.Contains("EventID=105]]]"));
            Check.True(xml.Contains("Microsoft-Windows-NetworkProfile/Operational"));
            Check.True(xml.Contains("EventID=10000"));
            Check.True(xml.Contains("EventID=10000]]&lt;/Select&gt;"));
            Check.True(!xml.Contains("EventID=10000]]]"));
            Check.True(xml.Contains("<DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>"));
            Check.True(xml.Contains("<StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>"));
            Check.True(xml.Contains("<MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>"));
            Check.True(xml.Contains("<LogonType>InteractiveToken</LogonType>"));
            Check.True(xml.Contains("<RunLevel>LeastPrivilege</RunLevel>"));
            Check.True(xml.Contains("<Arguments>--power-ethernet-check</Arguments>"));
            Check.True(xml.Contains("<ExecutionTimeLimit>PT5M</ExecutionTimeLimit>"));
            Check.True(xml.Contains("S-1-5-21-1-2-3-1001"));
            Check.True(xml.Contains(PowerEthernetTasks.Escape(path)));
            new System.Xml.XmlDocument().LoadXml(xml);
        }
        [Test("power-ethernet")] public static void TaskXmlRejectsInvalidPathAndSid() {
            Check.Throws<ArgumentException>(()=>PowerEthernetTasks.BuildTaskXml("relative.exe","S-1-5-21-1"));
            Check.Throws<ArgumentException>(()=>PowerEthernetTasks.BuildTaskXml(@"C:\a.exe","bad<S"));
            Check.Throws<ArgumentException>(()=>PowerEthernetTasks.BuildTaskXml(@"C:\a.exe",""));
            Check.Throws<ArgumentException>(()=>PowerEthernetTasks.BuildTaskXml(@"C:\a.exe","S-1-5-21-1\"><Task"));
        }
        [Test("power-ethernet")] public static void TaskMarkerTracksExecutablePathAndRemoval() {
            string dir=MakeDir("campus-power-marker-");
            try {
                var marker=new PowerEthernetTaskMarker(dir);
                Check.True(!marker.IsInstalled);
                Check.True(marker.NeedsInstall(true,@"C:\A\CampusLogin.exe"));
                marker.Mark(@"C:\A\CampusLogin.exe");
                Check.True(marker.IsInstalled);
                Check.True(!marker.NeedsInstall(true,@"C:\A\CampusLogin.exe"));
                Check.True(marker.NeedsInstall(true,@"C:\B\CampusLogin.exe"));
                Check.True(marker.NeedsInstall(false,@"C:\A\CampusLogin.exe"));
                marker.Clear();Check.True(!marker.IsInstalled);
                Check.True(!marker.NeedsInstall(false,@"C:\A\CampusLogin.exe"));
            } finally {if(Directory.Exists(dir))Directory.Delete(dir,true);}
        }

        [Test("power-ethernet")] public static void StartupSkipsWithoutProbeWhenPowerOrEthernetMissing() {
            string dir=MakeDir("campus-power-skip-");
            try {
                var store=new ConfigurationStore(dir,new TestProtector());Save(store);
                foreach(var state in new[]{new FakeConnectionState{Power=false,Ethernet=true},new FakeConnectionState{Power=true,Ethernet=false},new FakeConnectionState{Power=false,Ethernet=false}}) {
                    var transport=new CountingTransport();
                    using(var form=CreateFormWithFake(store,true,state,transport)) {
                        form.StartPosition=FormStartPosition.Manual;form.Location=new System.Drawing.Point(-5000,-5000);form.Show();
                        PumpUntil(()=>form.IsDisposed);
                    }
                    Check.Equal(0,transport.Probes);Check.Equal(0,transport.Logins);
                }
            } finally {if(Directory.Exists(dir))Directory.Delete(dir,true);}
        }
        [Test("power-ethernet")] public static void StartupWithBothConditionsRunsOnceAndCloses() {
            string dir=MakeDir("campus-power-once-");
            try {
                var store=new ConfigurationStore(dir,new TestProtector());Save(store);
                var state=new FakeConnectionState{Power=true,Ethernet=true};
                var transport=new CountingTransport();
                using(var form=CreateFormWithFake(store,true,state,transport)) {
                    form.StartPosition=FormStartPosition.Manual;form.Location=new System.Drawing.Point(-5000,-5000);form.Show();
                    PumpUntil(()=>form.IsDisposed);
                }
                Check.Equal(2,transport.Probes);Check.Equal(1,transport.Logins);
            } finally {if(Directory.Exists(dir))Directory.Delete(dir,true);}
        }
        [Test("power-ethernet")] public static void StartupDoesNotRunWhenFeatureDisabled() {
            string dir=MakeDir("campus-power-off-");
            try {
                var store=new ConfigurationStore(dir,new TestProtector());
                store.Save(new LoginSettings{StudentId="test",Password="pw",Carrier=Carrier.Campus,WindowMode=StartupWindowMode.Silent,AutoConnectOnPowerAndEthernet=false});
                var state=new FakeConnectionState{Power=true,Ethernet=true};
                var transport=new CountingTransport();
                using(var form=CreateFormWithFake(store,true,state,transport)) {
                    form.StartPosition=FormStartPosition.Manual;form.Location=new System.Drawing.Point(-5000,-5000);form.Show();
                    // 功能关闭时，仍只做原有的开机自动登录一次（不进入电源/网线判断）
                    PumpUntil(()=>form.IsDisposed);
                }
                Check.Equal(2,transport.Probes);
            } finally {if(Directory.Exists(dir))Directory.Delete(dir,true);}
        }
        [Test("power-ethernet")] public static void StartupAbortsProbeWhenConditionsDropDuringStabilityWait() {
            string dir=MakeDir("campus-power-drop-");
            try {
                var store=new ConfigurationStore(dir,new TestProtector());Save(store);
                var state=new FakeConnectionState{Power=true,Ethernet=true};
                var transport=new CountingTransport();
                using(var form=new MainForm(store,new StartupRegistration(new MemoryStartupStore()),new LoginCoordinator(CampusProfile.Default,new FakeNetwork(),transport,new FakeWaiter(),new FakeHotspot()),true,ActivityLog.Disabled,state,new FakePowerTasks(),new FakePresenter(),()=>0,new PowerEthernetStartupDelay(150))) {
                    form.StartPosition=FormStartPosition.Manual;form.Location=new System.Drawing.Point(-5000,-5000);form.Show();
                    Thread.Sleep(40);state.Power=false;
                    PumpUntil(()=>form.IsDisposed,3000);
                }
                Check.Equal(0,transport.Probes);Check.Equal(0,transport.Logins);
            } finally {if(Directory.Exists(dir))Directory.Delete(dir,true);}
        }
        [Test("power-ethernet")] public static void SavingSettingsInstallsOrRemovesTaskAndMarker() {
            string dir=MakeDir("campus-power-save-");
            try {
                var store=new ConfigurationStore(dir,new TestProtector());
                Save(store,false);
                var state=new FakeConnectionState{Power=false,Ethernet=false};
                var tasks=new FakePowerTasks();
                using(var form=CreateFormWithFake(store,false,state,new CountingTransport(),tasks)) {
                    form.StartPosition=FormStartPosition.Manual;form.Location=new System.Drawing.Point(-5000,-5000);form.Show();
                    var check=(CheckBox)form.Controls.Find("autoConnectPowerEthernet",true).Single();
                    check.Checked=true;
                    ((Button)form.Controls.Find("save",true).Single()).PerformClick();
                    Check.Equal(1,tasks.Installs);Check.Equal(0,tasks.Removes);
                    Check.True(form.PowerEthernetAutoLoginActive);
                    check.Checked=false;
                    ((Button)form.Controls.Find("save",true).Single()).PerformClick();
                    Check.Equal(1,tasks.Removes);Check.True(!form.PowerEthernetAutoLoginActive);
                }
            } finally {if(Directory.Exists(dir))Directory.Delete(dir,true);}
        }
        [Test("power-ethernet")] public static void FailedTaskInstallReportsErrorAndLeavesFeatureOff() {
            string dir=MakeDir("campus-power-fail-");
            try {
                var store=new ConfigurationStore(dir,new TestProtector());Save(store,false);
                var tasks=new FakePowerTasks{FailInstall=true};
                var state=new FakeConnectionState{Power=false,Ethernet=false};
                using(var form=CreateFormWithFake(store,false,state,new CountingTransport(),tasks)) {
                    form.StartPosition=FormStartPosition.Manual;form.Location=new System.Drawing.Point(-5000,-5000);form.Show();
                    var check=(CheckBox)form.Controls.Find("autoConnectPowerEthernet",true).Single();
                    check.Checked=true;
                    ((Button)form.Controls.Find("save",true).Single()).PerformClick();
                    Check.True(((Label)form.Controls.Find("status",true).Single()).Text.Contains("事件触发任务"));
                    Check.True(!form.PowerEthernetAutoLoginActive);
                }
                // 失败后配置不会启用该功能
                Check.True(!store.Load().AutoConnectOnPowerAndEthernet);
            } finally {if(Directory.Exists(dir))Directory.Delete(dir,true);}
        }
        [Test("power-ethernet")] public static void ExistingTaskMarkerIsEnoughForActiveState() {
            string dir=MakeDir("campus-power-active-");
            try {
                var store=new ConfigurationStore(dir,new TestProtector());Save(store,true);
                var tasks=new FakePowerTasks();
                var state=new FakeConnectionState{Power=false,Ethernet=false};
                using(var form=CreateFormWithFake(store,true,state,new CountingTransport(),tasks)) {
                    form.StartPosition=FormStartPosition.Manual;form.Location=new System.Drawing.Point(-5000,-5000);form.Show();
                    Check.True(!form.PowerEthernetAutoLoginActive);
                    Check.Equal(0,tasks.Installs);
                }
                var marker=new PowerEthernetTaskMarker(dir);
                marker.Mark(Path.Combine(dir,"CampusLogin.exe"));
                using(var form=CreateFormWithFake(store,true,state,new CountingTransport(),tasks)) {
                    form.StartPosition=FormStartPosition.Manual;form.Location=new System.Drawing.Point(-5000,-5000);form.Show();
                    Check.True(form.PowerEthernetAutoLoginActive);
                    PumpUntil(()=>form.IsDisposed);
                }
                Check.Equal(0,tasks.Installs);
            } finally {if(Directory.Exists(dir))Directory.Delete(dir,true);}
        }
    }
}
