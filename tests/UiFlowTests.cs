using System; using System.IO; using System.Linq; using System.Threading; using System.Threading.Tasks; using System.Windows.Forms;
namespace CampusLogin.Tests {
    public static class UiFlowTests {
        private static T Field<T>(MainForm f,string name) where T:Control {return (T)f.Controls.Find(name,true).Single();}
        private sealed class AcceptAllPowerTasks:IPowerEthernetTaskService {
            public bool Install(string executablePath,out string error){error="";return true;}
            public bool Remove(out string error){error="";return true;}
        }
        private sealed class SilentPresenter:IPowerEthernetTaskPresenter { public void Show(string message){} }
        private static void WithForm(Action<MainForm,FakeTransport,MemoryStartupStore> test) {
            var dir=Path.Combine(Path.GetTempPath(),"campus-ui-"+Guid.NewGuid().ToString("N"));
            var t=new FakeTransport();var startup=new MemoryStartupStore();
            using(var form=new MainForm(new ConfigurationStore(dir,new TestProtector()),new StartupRegistration(startup),new LoginCoordinator(CampusProfile.Default,new FakeNetwork(),t,new FakeWaiter(),new FakeHotspot()),false,null,null,new AcceptAllPowerTasks(),new SilentPresenter())) {try{test(form,t,startup);}finally{if(Directory.Exists(dir))Directory.Delete(dir,true);}}
        }
        [Test("ui")] public static void FirstRunHasEmptyCredentialsAndNoStartup(){WithForm((f,t,s)=>{Check.Equal("",Field<TextBox>(f,"student").Text);Check.True(Field<TextBox>(f,"password").UseSystemPasswordChar);Check.Equal(-1,Field<ComboBox>(f,"carrier").SelectedIndex);Check.True(!Field<CheckBox>(f,"autoStart").Checked);Check.True(!Field<CheckBox>(f,"suppressBrowser").Checked);});}
        [Test("ui")] public static void InvalidInputNeverSubmits(){WithForm((f,t,s)=>{f.RunLoginAsync(false).GetAwaiter().GetResult();Check.Equal(0,t.LoginCalls);Check.True(Field<Label>(f,"status").Text.Length>0);});}
        [Test("ui")] public static void SaveAndLoginUpdatesVisibleState(){WithForm((f,t,s)=>{Field<TextBox>(f,"student").Text="test";Field<TextBox>(f,"password").Text="pw";Field<ComboBox>(f,"carrier").SelectedIndex=2;t.Probe.Enqueue(true);t.Reply=new TransportReply{StatusCode=200,Body="{\"result\":1}"};f.RunLoginAsync(false).GetAwaiter().GetResult();Check.True(Field<Label>(f,"status").Text.Contains("已联网"));Check.True(Field<Button>(f,"login").Enabled);});}
        [Test("ui")] public static void StartupWriteFailureIsShownAndStopsLogin(){WithForm((f,t,s)=>{Field<TextBox>(f,"student").Text="test";Field<TextBox>(f,"password").Text="pw";Field<ComboBox>(f,"carrier").SelectedIndex=0;Field<CheckBox>(f,"autoStart").Checked=true;s.FailWrite=true;f.RunLoginAsync(false).GetAwaiter().GetResult();Check.Equal(0,t.LoginCalls);Check.True(Field<Label>(f,"status").Text.Contains("自启"));Check.True(Field<Button>(f,"login").Enabled);});}
        [Test("ui")] public static void StartupSuccessPolicyRequiresVerifiedOnline(){Check.True(MainForm.ShouldExitAfterStartup(LoginResult.Of(LoginState.Online,""),false));Check.True(!MainForm.ShouldExitAfterStartup(LoginResult.Of(LoginState.AuthenticatedUnverified,""),false));Check.True(MainForm.ShouldExitAfterStartup(new LoginResult{State=LoginState.Online,Hotspot=new HotspotResult{Success=false}},false));Check.True(!MainForm.ShouldExitAfterStartup(LoginResult.Of(LoginState.Online,""),true));Check.True(!MainForm.ShouldExitAfterStartup(new LoginResult{State=LoginState.Online,Hotspot=new HotspotResult{Success=false}},true));}
        [Test("ui")] public static void DisposingTwiceIsSafe(){WithForm((f,t,s)=>{f.Dispose();f.Dispose();});}
        private static void PumpUntil(Func<bool> condition){var watch=System.Diagnostics.Stopwatch.StartNew();while(!condition()&&watch.ElapsedMilliseconds<2000){Application.DoEvents();Thread.Sleep(5);}Check.True(condition());}
        private static void StartupWindow(bool online) {
            var dir=Path.Combine(Path.GetTempPath(),"campus-startup-"+Guid.NewGuid().ToString("N"));
            try {
                var store=new ConfigurationStore(dir,new TestProtector());store.Save(new LoginSettings{StudentId="test",Password="pw",Carrier=Carrier.Campus,WindowMode=StartupWindowMode.OnLoginFailure});
                var t=new FakeTransport{Reply=new TransportReply{StatusCode=200,Body="{\"result\":0}"}};t.Probe.Enqueue(online);
                using(var f=new MainForm(store,new StartupRegistration(new MemoryStartupStore()),new LoginCoordinator(CampusProfile.Default,new FakeNetwork(),t,new FakeWaiter(),new FakeHotspot()),true)) {
                    f.StartPosition=FormStartPosition.Manual;f.Location=new System.Drawing.Point(-5000,-5000);f.Show();Check.True(!f.Visible);
                    PumpUntil(()=>f.IsDisposed||f.Visible);
                    Check.Equal(online,f.IsDisposed);if(!online)Check.True(Field<Label>(f,"status").Text.Contains("拒绝"));
                }
            } finally {if(Directory.Exists(dir))Directory.Delete(dir,true);}
        }
        [Test("ui")] public static void HiddenStartupClosesOnOnline(){StartupWindow(true);}
        [Test("ui")] public static void HiddenStartupRevealsFailure(){StartupWindow(false);}
        private sealed class WaitingTransport:ILoginTransport {
            public readonly TaskCompletionSource<bool> Completion=new TaskCompletionSource<bool>(); public int Probes;
            public Task<bool> IsOnlineAsync(System.Net.IPAddress ip,CancellationToken ct){Probes++;ct.Register(()=>Completion.TrySetCanceled());return Completion.Task;}
            public Task<TransportReply> LoginAsync(Uri uri,System.Net.IPAddress ip,CancellationToken ct){throw new Exception("Should not authenticate");}
        }
        [Test("ui")] public static void RepeatedClickDoesNotDuplicatePendingLogin(){
            var dir=Path.Combine(Path.GetTempPath(),"campus-busy-"+Guid.NewGuid().ToString("N"));var t=new WaitingTransport();
            try {using(var f=new MainForm(new ConfigurationStore(dir,new TestProtector()),new StartupRegistration(new MemoryStartupStore()),new LoginCoordinator(CampusProfile.Default,new FakeNetwork(),t,new FakeWaiter(),new FakeHotspot()),false,null,null,new AcceptAllPowerTasks(),new SilentPresenter())) {
                Field<TextBox>(f,"student").Text="test";Field<TextBox>(f,"password").Text="pw";Field<ComboBox>(f,"carrier").SelectedIndex=0;
                var first=f.RunLoginAsync(false);f.RunLoginAsync(false).GetAwaiter().GetResult();Check.Equal(1,t.Probes);Check.True(!Field<Button>(f,"login").Enabled);
                t.Completion.SetResult(true);PumpUntil(()=>first.IsCompleted);first.GetAwaiter().GetResult();Check.True(Field<Button>(f,"login").Enabled);
            }}finally{if(Directory.Exists(dir))Directory.Delete(dir,true);}
        }
        [Test("render")] public static void RenderWindowPreview(){WithForm((f,t,s)=>{f.StartPosition=FormStartPosition.Manual;f.Location=new System.Drawing.Point(-5000,-5000);f.ShowInTaskbar=false;f.Show();Application.DoEvents();f.PerformLayout();Directory.CreateDirectory("artifacts");using(var bitmap=new System.Drawing.Bitmap(f.Width,f.Height)){f.DrawToBitmap(bitmap,new System.Drawing.Rectangle(0,0,f.Width,f.Height));bitmap.Save("artifacts/window-preview.png");}});}
    }
}
