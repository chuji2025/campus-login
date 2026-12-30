using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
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
        private sealed class BlockingTransport:ILoginTransport {
            public int Probes,Logins; public TaskCompletionSource<bool> Started=new TaskCompletionSource<bool>();
            public Task<bool> IsOnlineAsync(IPAddress ip,CancellationToken ct) {
                Probes++;Started.TrySetResult(true);
                var tcs=new TaskCompletionSource<bool>();
                ct.Register(()=>tcs.TrySetCanceled());
                return tcs.Task;
            }
            public Task<TransportReply> LoginAsync(Uri uri,IPAddress ip,CancellationToken ct) {Logins++;throw new Exception("Tests must not authenticate.");}
        }
        private sealed class GateTransport:ILoginTransport {
            public int Probes,Logins; public Queue<bool> ProbeResults=new Queue<bool>();
            public Task<bool> IsOnlineAsync(IPAddress ip,CancellationToken ct) {
                Probes++;return Task.FromResult(ProbeResults.Count==0?false:ProbeResults.Dequeue());
            }
            public Task<TransportReply> LoginAsync(Uri uri,IPAddress ip,CancellationToken ct) {Logins++;throw new Exception("Tests must not authenticate.");}
        }

        [Test("power-ethernet")] public static void DoesNotProbeUntilBothConditionsAreStable() {
            long clock=10;var policy=new PowerEthernetPolicy(5000,30000,120000);
            Check.Equal(PowerEthernetDecision.None,policy.Update(true,false,clock,true));
            clock+=60000;Check.Equal(PowerEthernetDecision.None,policy.Update(true,false,clock,true));
            Check.Equal(PowerEthernetDecision.None,policy.Update(true,true,clock,true));
            clock+=4999;Check.Equal(PowerEthernetDecision.None,policy.Update(true,true,clock,true));
            Check.True(!policy.AttemptInFlight);
            clock+=1;Check.Equal(PowerEthernetDecision.Attempt,policy.Update(true,true,clock,true));
            Check.True(policy.AttemptInFlight);
        }
        [Test("power-ethernet")] public static void StabilityClockRestartsWhenAConditionDrops() {
            var policy=new PowerEthernetPolicy(5000,30000,120000);
            policy.Update(true,true,0,true);policy.Update(true,true,4000,true);
            policy.Update(false,true,4500,true);
            Check.True(!policy.ConditionsMet);Check.True(!policy.Update(true,true,5000,true).Equals(PowerEthernetDecision.Attempt));
            policy.Update(true,true,6000,true);
            Check.Equal(PowerEthernetDecision.None,policy.Update(true,true,9999,true));
            Check.Equal(PowerEthernetDecision.Attempt,policy.Update(true,true,10000,true));
        }
        [Test("power-ethernet")] public static void TransientFailuresBackOffExponentiallyUntilCap() {
            var policy=new PowerEthernetPolicy(5000,30000,120000);
            long now=0;policy.Update(true,true,now,true);Check.Equal(PowerEthernetDecision.Attempt,policy.Update(true,true,5000,true));now=5000;
            int gen=policy.Generation;
            Check.Equal(30000,policy.CompleteAttempt(LoginResult.Of(LoginState.TemporaryFailure,""),now,gen));
            Check.Equal(PowerEthernetDecision.None,policy.Update(true,true,now+29999,true));
            Check.Equal(PowerEthernetDecision.Attempt,policy.Update(true,true,now+30000,true));gen=policy.Generation;now+=30000;
            Check.Equal(60000,policy.CompleteAttempt(LoginResult.Of(LoginState.TemporaryFailure,""),now,gen));
            Check.Equal(PowerEthernetDecision.Attempt,policy.Update(true,true,now+60000,true));gen=policy.Generation;now+=60000;
            Check.Equal(120000,policy.CompleteAttempt(LoginResult.Of(LoginState.MissingNetwork,""),now,gen));
            Check.Equal(PowerEthernetDecision.Attempt,policy.Update(true,true,now+120000,true));gen=policy.Generation;now+=120000;
            Check.Equal(120000,policy.CompleteAttempt(LoginResult.Of(LoginState.MissingNetwork,""),now,gen));
        }
        [Test("power-ethernet")] public static void OnlineStaysQuietUntilConditionsDrop() {
            var policy=new PowerEthernetPolicy(5000,30000,120000);
            policy.Update(true,true,0,true);policy.Update(true,true,5000,true);int gen=policy.Generation;
            Check.Equal(0,policy.CompleteAttempt(LoginResult.Of(LoginState.Online,""),6000,gen));
            for(long t=7000;t<600000;t+=1000)Check.Equal(PowerEthernetDecision.None,policy.Update(true,true,t,true));
            policy.Update(false,true,600001,true);
            Check.True(!policy.Online);
            policy.Update(true,true,600002,true);
            Check.Equal(PowerEthernetDecision.None,policy.Update(true,true,604999,true));
            Check.Equal(PowerEthernetDecision.Attempt,policy.Update(true,true,605002,true));
        }
        [Test("power-ethernet")] public static void InvalidCredentialsHaltUntilConditionsChange() {
            var policy=new PowerEthernetPolicy(5000,30000,120000);
            policy.Update(true,true,0,true);policy.Update(true,true,5000,true);int gen=policy.Generation;
            policy.CompleteAttempt(LoginResult.Of(LoginState.InvalidCredentials,""),6000,gen);
            Check.True(policy.Halted);
            for(long t=7000;t<100000;t+=1000)Check.Equal(PowerEthernetDecision.None,policy.Update(true,true,t,true));
            policy.Update(true,false,100001,true);
            Check.True(!policy.Halted);
            policy.Update(true,true,100002,true);
            Check.Equal(PowerEthernetDecision.None,policy.Update(true,true,105001,true));
            Check.Equal(PowerEthernetDecision.Attempt,policy.Update(true,true,105002,true));
        }

        private static void PumpUntil(Func<bool> condition,int milliseconds=3000) {
            var watch=Stopwatch.StartNew();
            while(!condition()&&watch.ElapsedMilliseconds<milliseconds){Application.DoEvents();Thread.Sleep(5);}
            Check.True(condition());
        }
        private static string MakeDir(string prefix) {
            string dir=Path.Combine(Path.GetTempPath(),prefix+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);return dir;
        }
        private static void WaitForForm(MainForm form) {form.StartPosition=FormStartPosition.Manual;form.Location=new System.Drawing.Point(-5000,-5000);form.Show();}

        [Test("power-ethernet")] public static void StartupWaitsForPowerAndCableBeforeAnyProbe() {
            var state=new FakeConnectionState();var transport=new GateTransport();
            string dir=MakeDir("campus-power-wait-");
            try {
                var store=new ConfigurationStore(dir,new TestProtector());
                store.Save(new LoginSettings{StudentId="test",Password="pw",Carrier=Carrier.Campus,WindowMode=StartupWindowMode.Silent,AutoConnectOnPowerAndEthernet=true});
                using(var form=new MainForm(store,new StartupRegistration(new MemoryStartupStore()),new LoginCoordinator(CampusProfile.Default,new FakeNetwork(),transport,new FakeWaiter(),new FakeHotspot()),true,null,state,new PowerEthernetPolicy(100,5000,10000))) {
                    WaitForForm(form);PumpUntil(()=>form.AutoMonitorActive);
                    Check.True(!form.IsDisposed);Check.True(!form.Visible);Check.Equal(0,transport.Probes);
                    state.Power=true;Thread.Sleep(250);Application.DoEvents();
                    Check.Equal(0,transport.Probes);
                    state.Power=false;state.Ethernet=true;Thread.Sleep(250);Application.DoEvents();
                    Check.Equal(0,transport.Probes);
                    state.Power=true;Thread.Sleep(250);Application.DoEvents();
                    Check.Equal(0,transport.Probes);
                    PumpUntil(()=>transport.Probes==1,2000);
                    Check.Equal(1,transport.Probes);
                }
            } finally {if(Directory.Exists(dir))Directory.Delete(dir,true);}
        }
        [Test("power-ethernet")] public static void SuccessfulReconnectKeepsResidentWatcherWithoutReprobing() {
            var state=new FakeConnectionState{Power=true,Ethernet=true};var transport=new GateTransport();
            string dir=MakeDir("campus-power-online-");
            try {
                var store=new ConfigurationStore(dir,new TestProtector());
                store.Save(new LoginSettings{StudentId="test",Password="pw",Carrier=Carrier.Campus,WindowMode=StartupWindowMode.Silent,AutoConnectOnPowerAndEthernet=true});
                using(var form=new MainForm(store,new StartupRegistration(new MemoryStartupStore()),new LoginCoordinator(CampusProfile.Default,new FakeNetwork(),transport,new FakeWaiter(),new FakeHotspot()),true,null,state,new PowerEthernetPolicy(30,5000,10000))) {
                    WaitForForm(form);PumpUntil(()=>transport.Probes==1);
                    for(int i=0;i<20;i++){Application.DoEvents();Thread.Sleep(25);}
                    Check.True(!form.IsDisposed);Check.True(form.AutoMonitorActive);Check.True(!form.Visible);Check.Equal(1,transport.Probes);
                }
            } finally {if(Directory.Exists(dir))Directory.Delete(dir,true);}
        }
        [Test("power-ethernet")] public static void LosingPowerDuringProbeCancelsItAndWaitsAgainAfterRestore() {
            var dir=MakeDir("campus-power-cancel-");
            try {
                var store=new ConfigurationStore(dir,new TestProtector());
                store.Save(new LoginSettings{StudentId="test",Password="pw",Carrier=Carrier.Campus,WindowMode=StartupWindowMode.Silent,AutoConnectOnPowerAndEthernet=true});
                var state=new FakeConnectionState{Power=true,Ethernet=true};var transport=new BlockingTransport();
                using(var form=new MainForm(store,new StartupRegistration(new MemoryStartupStore()),new LoginCoordinator(CampusProfile.Default,new FakeNetwork(),transport,new FakeWaiter(),new FakeHotspot()),true,null,state,new PowerEthernetPolicy(30,5000,10000))) {
                    WaitForForm(form);PumpUntil(()=>transport.Probes==1);
                    state.Power=false;
                    PumpUntil(()=>form.IsHandleCreated&&!form.IsDisposed&&transport.Probes==1&&form.Controls.Find("login",true).Single().Enabled);
                    Check.Equal(1,transport.Probes);
                    state.Power=true;PumpUntil(()=>transport.Probes==2,2000);
                    Check.Equal(2,transport.Probes);Check.Equal(0,transport.Logins);
                }
            } finally {if(Directory.Exists(dir))Directory.Delete(dir,true);}
        }
        [Test("power-ethernet")] public static void TransientProbeFailureBacksOffWithoutAnotherProbe() {
            var dir=MakeDir("campus-power-backoff-");
            try {
                var store=new ConfigurationStore(dir,new TestProtector());
                store.Save(new LoginSettings{StudentId="test",Password="pw",Carrier=Carrier.Campus,WindowMode=StartupWindowMode.Silent,AutoConnectOnPowerAndEthernet=true});
                var state=new FakeConnectionState{Power=true,Ethernet=true};var transport=new GateTransport();
                transport.ProbeResults.Enqueue(false);transport.ProbeResults.Enqueue(true);
                using(var form=new MainForm(store,new StartupRegistration(new MemoryStartupStore()),new LoginCoordinator(CampusProfile.Default,new FakeNetwork(),transport,new FakeWaiter(),new FakeHotspot()),true,null,state,new PowerEthernetPolicy(30,250,500))) {
                    WaitForForm(form);PumpUntil(()=>transport.Probes==1);
                    for(int i=0;i<12;i++){Application.DoEvents();Thread.Sleep(10);}
                    Check.Equal(1,transport.Probes);
                    PumpUntil(()=>transport.Probes==2,2000);
                    Check.Equal(2,transport.Probes);
                }
            } finally {if(Directory.Exists(dir))Directory.Delete(dir,true);}
        }
        [Test("power-ethernet")] public static void LegacyConfigWithoutFieldEnablesTheFeature() {
            var dir=MakeDir("campus-power-legacy-");
            try {
                var store=new ConfigurationStore(dir,new TestProtector());
                File.WriteAllText(Path.Combine(dir,"config.json"),"{\"SchemaVersion\":1,\"StudentId\":\"test\",\"Carrier\":0,\"EncryptedPassword\":\"Ki0=\",\"AutoStart\":true,\"EnableHotspot\":false}");
                Check.True(store.Load().AutoConnectOnPowerAndEthernet);
                store.Save(new LoginSettings{StudentId="test",Password="pw",Carrier=Carrier.Campus,AutoConnectOnPowerAndEthernet=false});
                Check.True(!store.Load().AutoConnectOnPowerAndEthernet);
            } finally {if(Directory.Exists(dir))Directory.Delete(dir,true);}
        }
        [Test("power-ethernet")] public static void DisablingFeatureFromUiStopsTheResidentWatcher() {
            var dir=MakeDir("campus-power-toggle-");
            try {
                var store=new ConfigurationStore(dir,new TestProtector());
                store.Save(new LoginSettings{StudentId="test",Password="pw",Carrier=Carrier.Campus,AutoConnectOnPowerAndEthernet=true});
                var state=new FakeConnectionState{Power=true,Ethernet=true};
                using(var form=new MainForm(store,new StartupRegistration(new MemoryStartupStore()),new LoginCoordinator(CampusProfile.Default,new FakeNetwork(),new FakeTransport(),new FakeWaiter(),new FakeHotspot()),false,null,state,new PowerEthernetPolicy(30,5000,10000))) {
                    WaitForForm(form);PumpUntil(()=>form.AutoMonitorActive);
                    ((CheckBox)form.Controls.Find("autoConnectPowerEthernet",true).Single()).Checked=false;
                    ((Button)form.Controls.Find("save",true).Single()).PerformClick();
                    Check.True(!form.AutoMonitorActive);
                }
            } finally {if(Directory.Exists(dir))Directory.Delete(dir,true);}
        }
    }
}
