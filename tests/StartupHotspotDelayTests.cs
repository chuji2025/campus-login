using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
namespace CampusLogin.Tests {
    public static class StartupHotspotDelayTests {
        private static LoginSettings Settings(){return new LoginSettings{StudentId="test",Password="pw",Carrier=Carrier.Campus,EnableHotspot=true};}
        private static void SetDelay(LoginSettings settings,int seconds){settings.StartupHotspotDelaySeconds=seconds;}
        private static int GetDelay(LoginSettings settings){return settings.StartupHotspotDelaySeconds;}
        private static FakeTransport Online(){var transport=new FakeTransport();transport.Probe.Enqueue(true);return transport;}
        private static LoginCoordinator Coordinator(FakeTransport transport,IWaiter waiter,FakeHotspot hotspot){return new LoginCoordinator(CampusProfile.Default,new FakeNetwork(),transport,waiter,hotspot);}
        private sealed class HoldingWaiter:IWaiter {
            public int RequestedMs;public readonly TaskCompletionSource<int> Completion=new TaskCompletionSource<int>();
            public Task DelayAsync(int milliseconds,CancellationToken ct){RequestedMs=milliseconds;return Completion.Task;}
        }
        [Test("startup-hotspot-delay")] public static void AutomaticHotspotWaitsAfterOnlineUntilDelayCompletes(){
            var transport=Online();var waiter=new HoldingWaiter();var hotspot=new FakeHotspot();
            var pending=Coordinator(transport,waiter,hotspot).RunAsync(Settings(),true,null,CancellationToken.None);
            try {Check.Equal(30000,waiter.RequestedMs);Check.Equal(0,transport.LoginCalls);Check.Equal(0,hotspot.Calls);Check.True(!pending.IsCompleted);}
            finally {waiter.Completion.TrySetResult(0);}
            Check.Equal(LoginState.Online,pending.GetAwaiter().GetResult().State);Check.Equal(1,hotspot.Calls);
        }
        [Test("startup-hotspot-delay")] public static void AuthenticationCompletesBeforeTheHotspotDelay(){
            var transport=new FakeTransport();transport.Probe.Enqueue(false);transport.Probe.Enqueue(true);
            var hotspot=new FakeHotspot();var waiter=new FakeWaiter{OnWait=()=>{Check.Equal(1,transport.LoginCalls);Check.Equal(0,hotspot.Calls);}};
            var result=Coordinator(transport,waiter,hotspot).RunAsync(Settings(),true,null,CancellationToken.None).GetAwaiter().GetResult();
            Check.Equal(LoginState.Online,result.State);Check.Equal(32000,waiter.Total);Check.Equal(1,hotspot.Calls);
        }
        [Test("startup-hotspot-delay")] public static void ManualLoginDoesNotWaitForTheStartupHotspotDelay(){
            var waiter=new FakeWaiter();var hotspot=new FakeHotspot();
            var result=Coordinator(Online(),waiter,hotspot).RunAsync(Settings(),false,null,CancellationToken.None).GetAwaiter().GetResult();
            Check.Equal(LoginState.Online,result.State);Check.Equal(0,waiter.Total);Check.Equal(1,hotspot.Calls);
        }
        [Test("startup-hotspot-delay")] public static void DisabledHotspotDoesNotDelayAutomaticLogin(){
            var settings=Settings();settings.EnableHotspot=false;var waiter=new FakeWaiter();var hotspot=new FakeHotspot();
            var result=Coordinator(Online(),waiter,hotspot).RunAsync(settings,true,null,CancellationToken.None).GetAwaiter().GetResult();
            Check.Equal(LoginState.Online,result.State);Check.Equal(0,waiter.Total);Check.Equal(0,hotspot.Calls);
        }
        [Test("startup-hotspot-delay")] public static void UnverifiedLoginDoesNotWaitOrStartHotspot(){
            var waiter=new FakeWaiter();var hotspot=new FakeHotspot();
            var result=Coordinator(new FakeTransport(),waiter,hotspot).RunAsync(Settings(),true,null,CancellationToken.None).GetAwaiter().GetResult();
            Check.Equal(LoginState.AuthenticatedUnverified,result.State);Check.Equal(2000,waiter.Total);Check.Equal(0,hotspot.Calls);
        }
        [Test("startup-hotspot-delay")] public static void CancellationDuringHotspotDelayPreventsHotspotStart(){
            using(var cancellation=new CancellationTokenSource()){
                var waiter=new FakeWaiter{OnWait=()=>cancellation.Cancel()};var hotspot=new FakeHotspot();
                var result=Coordinator(Online(),waiter,hotspot).RunAsync(Settings(),true,null,cancellation.Token).GetAwaiter().GetResult();
                Check.Equal(LoginState.Cancelled,result.State);Check.Equal(0,hotspot.Calls);
            }
        }
        [Test("startup-hotspot-delay")] public static void ZeroDelayCanStartHotspotImmediately(){
            var settings=Settings();SetDelay(settings,0);var waiter=new FakeWaiter();var hotspot=new FakeHotspot();
            var result=Coordinator(Online(),waiter,hotspot).RunAsync(settings,true,null,CancellationToken.None).GetAwaiter().GetResult();
            Check.Equal(LoginState.Online,result.State);Check.Equal(0,waiter.Total);Check.Equal(1,hotspot.Calls);
        }
        private static void WithStore(Action<string,ConfigurationStore> test){
            string directory=Path.Combine(Path.GetTempPath(),"campus-delay-"+Guid.NewGuid().ToString("N"));Directory.CreateDirectory(directory);
            try{test(directory,new ConfigurationStore(directory,new TestProtector()));}finally{Directory.Delete(directory,true);}
        }
        [Test("startup-hotspot-delay")] public static void SavedHotspotDelayControlsTheNextAutomaticRun(){
            WithStore((directory,store)=>{
                var settings=Settings();SetDelay(settings,45);store.Save(settings);var waiter=new FakeWaiter();
                Coordinator(Online(),waiter,new FakeHotspot()).RunAsync(store.Load(),true,null,CancellationToken.None).GetAwaiter().GetResult();
                Check.Equal(45000,waiter.Total);
            });
        }
        [Test("startup-hotspot-delay")] public static void LegacyConfigurationDelaysHotspotAndPreservesCredentials(){
            WithStore((directory,store)=>{
                File.WriteAllText(Path.Combine(directory,"config.json"),"{\"SchemaVersion\":1,\"StudentId\":\"test\",\"Carrier\":0,\"EncryptedPassword\":\"Ki0=\",\"AutoStart\":true,\"EnableHotspot\":true}");
                var settings=store.Load();Check.Equal("pw",settings.Password);var waiter=new FakeWaiter();
                Coordinator(Online(),waiter,new FakeHotspot()).RunAsync(settings,true,null,CancellationToken.None).GetAwaiter().GetResult();
                Check.Equal(30000,waiter.Total);
            });
        }
        [Test("startup-hotspot-delay")] public static void OutOfRangeHotspotDelayIsRejectedWithoutReplacingConfiguration(){
            WithStore((directory,store)=>{
                store.Save(Settings());string path=Path.Combine(directory,"config.json"),before=File.ReadAllText(path);
                foreach(int seconds in new[]{-1,121}){var settings=Settings();SetDelay(settings,seconds);Check.Throws<ArgumentException>(()=>store.Save(settings));Check.Equal(before,File.ReadAllText(path));}
            });
        }
        [Test("startup-hotspot-delay")] public static void HotspotDelayCanBeChangedAndSavedFromTheWindow(){
            WithStore((directory,store)=>{
                store.Save(Settings());
                using(var form=new MainForm(store,new StartupRegistration(new MemoryStartupStore()),Coordinator(Online(),new FakeWaiter(),new FakeHotspot()),false)){
                    form.StartPosition=FormStartPosition.Manual;form.Location=new System.Drawing.Point(-5000,-5000);form.Show();
                    var field=form.Controls.Find("startupHotspotDelay",true).SingleOrDefault() as NumericUpDown;
                    Check.True(field!=null);field.Value=45;
                    ((Button)form.Controls.Find("save",true).Single()).PerformClick();
                    Check.Equal(45,GetDelay(store.Load()));
                }
            });
        }
    }
}
