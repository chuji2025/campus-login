using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
namespace CampusLogin.Tests {
    public static class WindowModeTests {
        private static T Field<T>(MainForm form,string name) where T:Control { return (T)form.Controls.Find(name,true).Single(); }
        private static void WithStore(Action<string,ConfigurationStore> test) {
            string dir=Path.Combine(Path.GetTempPath(),"campus-window-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(dir);
            try {test(dir,new ConfigurationStore(dir,new TestProtector()));} finally {Directory.Delete(dir,true);}
        }
        [Test("window-mode")] public static void WindowPreferenceSurvivesSaveAndReload() {
            WithStore((dir,store)=>{
                foreach(StartupWindowMode mode in Enum.GetValues(typeof(StartupWindowMode))) {
                    store.Save(new LoginSettings{StudentId="test",Password="pw",Carrier=Carrier.Campus,WindowMode=mode});
                    Check.Equal(mode,store.Load().WindowMode);
                }
            });
        }
        [Test("window-mode")] public static void OldConfigKeepsCredentialsAndDefaultsToSilent() {
            WithStore((dir,store)=>{
                File.WriteAllText(Path.Combine(dir,"config.json"),"{\"SchemaVersion\":1,\"StudentId\":\"test\",\"Carrier\":0,\"EncryptedPassword\":\"Ki0=\",\"AutoStart\":true,\"EnableHotspot\":true}");
                var settings=store.Load();Check.Equal("pw",settings.Password);Check.Equal(StartupWindowMode.Silent,settings.WindowMode);Check.True(settings.AutoStart&&settings.EnableHotspot);
            });
        }
        [Test("window-mode")] public static void WindowPreferenceCanBeSavedFromTheUi() {
            WithStore((dir,store)=>{
                store.Save(new LoginSettings{StudentId="test",Password="pw",Carrier=Carrier.Campus});
                using(var form=new MainForm(store,new StartupRegistration(new MemoryStartupStore()),Coordinator(true),false)) {
                    form.StartPosition=FormStartPosition.Manual;form.Location=new System.Drawing.Point(-5000,-5000);form.Show();
                    Field<ComboBox>(form,"windowMode").SelectedIndex=(int)StartupWindowMode.Always;
                    Field<Button>(form,"save").PerformClick();
                    Check.Equal(StartupWindowMode.Always,store.Load().WindowMode);
                    Check.True(form.Visible);
                }
            });
        }
        [Test("window-mode")] public static void SilentStartupClosesWithoutFlashingOnLoginFailure(){Run(StartupWindowMode.Silent,false,false,false,false);}
        [Test("window-mode")] public static void SilentStartupClosesOnSuccess(){Run(StartupWindowMode.Silent,true,false,false,false);}
        [Test("window-mode")] public static void FailureOnlyModeShowsLoginFailure(){Run(StartupWindowMode.OnLoginFailure,false,true,false,false);}
        [Test("window-mode")] public static void FailureOnlyModeClosesOnSuccess(){Run(StartupWindowMode.OnLoginFailure,true,false,false,false);}
        [Test("window-mode")] public static void AlwaysModeShowsProgressAndKeepsResult(){Run(StartupWindowMode.Always,true,true,false,false);}
        [Test("window-mode")] public static void UserCanRevealAndKeepASilentRun(){Run(StartupWindowMode.Silent,true,true,false,true);}
        [Test("window-mode")] public static void UnreadableStartupConfigDoesNotForceAWindow(){Run(StartupWindowMode.Silent,false,false,true,false);}
        private static LoginCoordinator Coordinator(bool online) {
            var network=new FakeNetwork();if(!online)network.Choice=new NetworkChoice{Failure=LoginState.MissingNetwork};
            return new LoginCoordinator(CampusProfile.Default,network,new DelayedOnlineProbe(),new FakeWaiter(),new FakeHotspot());
        }
        private sealed class DelayedOnlineProbe:ILoginTransport {
            public async Task<bool> IsOnlineAsync(System.Net.IPAddress ip,CancellationToken ct){await Task.Delay(60,ct).ConfigureAwait(false);return true;}
            public Task<TransportReply> LoginAsync(Uri uri,System.Net.IPAddress ip,CancellationToken ct){throw new Exception("Test must not send authentication.");}
        }
        private static void Run(StartupWindowMode mode,bool online,bool expectVisible,bool brokenConfig,bool reveal) {
            WithStore((dir,store)=>{
                if(brokenConfig)File.WriteAllText(Path.Combine(dir,"config.json"),"broken");
                else store.Save(new LoginSettings{StudentId="test",Password="pw",Carrier=Carrier.Campus,WindowMode=mode});
                bool seenVisible=false,seenBusy=false,timedOut=false,harnessClosed=false;
                using(var form=new MainForm(store,new StartupRegistration(new MemoryStartupStore()),Coordinator(online),true))
                using(var timer=new System.Windows.Forms.Timer{Interval=10}) {
                    form.StartPosition=FormStartPosition.Manual;form.Location=new System.Drawing.Point(-5000,-5000);
                    form.VisibleChanged+=(s,e)=>{if(form.Visible)seenVisible=true;};
                    var watch=System.Diagnostics.Stopwatch.StartNew();IntPtr handle=form.Handle;
                    timer.Tick+=(s,e)=>{
                        if(reveal&&!form.Visible)form.Reveal();
                        if(form.Visible&&!Field<Button>(form,"login").Enabled)seenBusy=true;
                        if(form.Visible&&Field<Button>(form,"login").Enabled){harnessClosed=true;form.Close();}
                        else if(watch.ElapsedMilliseconds>2000){timedOut=true;form.Close();}
                    };
                    timer.Start();Application.Run(form);
                    Check.True(!timedOut);Check.Equal(expectVisible,seenVisible);Check.Equal(expectVisible,harnessClosed);
                    if(mode==StartupWindowMode.Always)Check.True(seenBusy);
                }
            });
        }
    }
}
