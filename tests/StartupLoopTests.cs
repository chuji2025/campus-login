using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
namespace CampusLogin.Tests {
    public static class StartupLoopTests {
        [Test("diagnostics")] public static void FailedHiddenStartupShowsWindowAndLeavesStageEvidence() {
            string dir=Path.Combine(Path.GetTempPath(),"campus-loop-failure-"+Guid.NewGuid().ToString("N"));
            try {
                var store=new ConfigurationStore(dir,new TestProtector());
                store.Save(new LoginSettings{StudentId="PRIVATE_ID",Password="SECRET_VALUE",Carrier=Carrier.Campus,WindowMode=StartupWindowMode.OnLoginFailure});
                var log=new ActivityLog(dir,true);
                var network=new FakeNetwork{Choice=new NetworkChoice{Failure=LoginState.MissingNetwork}};
                bool revealed=false,timedOut=false;var watch=System.Diagnostics.Stopwatch.StartNew();
                using(var form=new MainForm(store,new StartupRegistration(new MemoryStartupStore()),new LoginCoordinator(CampusProfile.Default,network,new FakeTransport(),new FakeWaiter(),new FakeHotspot(),log),true,log))
                using(var timer=new System.Windows.Forms.Timer{Interval=20}) {
                    form.StartPosition=FormStartPosition.Manual;form.Location=new System.Drawing.Point(-5000,-5000);
                    IntPtr handle=form.Handle;
                    timer.Tick+=(s,e)=>{if(form.Visible){revealed=true;form.Close();}else if(watch.ElapsedMilliseconds>2000){timedOut=true;form.Close();}};
                    timer.Start();Application.Run(form);
                    Check.True(revealed&&!timedOut);
                }
                string text=File.ReadAllText(Path.Combine(dir,"startup.log"));
                Check.True(text.Contains("ConfigurationLoaded"));Check.True(text.Contains("AutomaticLoginStarted"));
                Check.True(text.Contains("WaitingForNetwork"));Check.True(text.Contains("Result=MissingNetwork"));
                Check.True(text.Contains("WindowRevealed"));Check.True(!text.Contains("AutomaticExit"));
                Check.True(!text.Contains("PRIVATE_ID")&&!text.Contains("SECRET_VALUE"));
            } finally {if(Directory.Exists(dir))Directory.Delete(dir,true);}
        }
        [Test("startup-loop")] public static void RealMessageLoopRunsHiddenStartupAndExits() { CheckHiddenOnlineExit(false); }
        [Test("startup-loop")] public static void OptionalHotspotFailureDoesNotLeaveStartupWindowOpen() { CheckHiddenOnlineExit(true); }
        private static void CheckHiddenOnlineExit(bool failHotspot) {
            string dir=Path.Combine(Path.GetTempPath(),"campus-loop-"+Guid.NewGuid().ToString("N"));
            try {
                var store=new ConfigurationStore(dir,new TestProtector());
                store.Save(new LoginSettings{StudentId="test",Password="pw",Carrier=Carrier.Campus,EnableHotspot=failHotspot});
                var transport=new DeferredProbe();bool timedOut=false;
                var log=new ActivityLog(dir,true);
                using(var form=new MainForm(store,new StartupRegistration(new MemoryStartupStore()),new LoginCoordinator(CampusProfile.Default,new FakeNetwork(),transport,new FakeWaiter(),new FakeHotspot{Success=!failHotspot},log),true,log))
                using(var timeout=new System.Windows.Forms.Timer{Interval=2000}) {
                    form.StartPosition=FormStartPosition.Manual;form.Location=new System.Drawing.Point(-5000,-5000);
                    IntPtr handle=form.Handle;
                    timeout.Tick+=(s,e)=>{timedOut=true;form.Close();};timeout.Start();
                    Application.Run(form);
                    Check.True(!timedOut);Check.Equal(1,transport.Probes);Check.True(form.IsDisposed);
                }
                string text=File.ReadAllText(Path.Combine(dir,"startup.log"));
                Check.True(text.Contains("ProbeOnline"));Check.True(text.Contains("Result=Online"));
                Check.True(text.Contains("AutomaticExit"));Check.True(!text.Contains("WindowRevealed"));
                if(failHotspot)Check.True(text.Contains("HotspotFailed"));
            }finally{if(Directory.Exists(dir))Directory.Delete(dir,true);}
        }
        private sealed class DeferredProbe:ILoginTransport {
            public int Probes;
            public async Task<bool> IsOnlineAsync(System.Net.IPAddress ip,CancellationToken ct){Probes++;await Task.Delay(30,ct).ConfigureAwait(false);return true;}
            public Task<TransportReply> LoginAsync(Uri uri,System.Net.IPAddress ip,CancellationToken ct){throw new Exception("Already-online test must not authenticate.");}
        }
    }
}
