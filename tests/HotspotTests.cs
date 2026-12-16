using System; using System.Threading; using System.Threading.Tasks; using System.IO; using System.Text; using System.Diagnostics;
namespace CampusLogin.Tests {
    public sealed class FakeHotspotRunner:IHotspotRunner { public string Output; public bool Timeout; public string Script; public Task<string> RunAsync(string encoded,CancellationToken ct){Script=Encoding.Unicode.GetString(Convert.FromBase64String(encoded));ct.ThrowIfCancellationRequested();if(Timeout)throw new TimeoutException();return Task.FromResult(Output);} }
    public static class HotspotTests {
        private static HotspotService Service(FakeHotspotRunner runner){return new HotspotService(runner,ip=>new Guid("11111111-2222-3333-4444-555555555555"));}
        [Test("hotspot")] public static void SelectedCampusAdapterReachesHelper(){var runner=new FakeHotspotRunner{Output="{\"state\":\"started\"}"};var id=new Guid("11111111-2222-3333-4444-555555555555");var service=new HotspotService(runner,ip=>id);service.StartAsync(System.Net.IPAddress.Parse("10.160.1.2"),CancellationToken.None).GetAwaiter().GetResult();Check.True(runner.Script.Contains("$CampusAdapterId='11111111-2222-3333-4444-555555555555'"));}
        [Test("hotspot")] public static void ProcessCancellationDoesNotDependOnAsyncContinuation(){
            string exe=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),@"WindowsPowerShell\v1.0\powershell.exe");
            using(var p=Process.Start(new ProcessStartInfo(exe,"-NoProfile -NonInteractive -Command Start-Sleep -Seconds 10"){UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden})){
                try {var c=new CancellationTokenSource();using(var ownership=new ProcessCancellation(p,c.Token)){c.Cancel();Check.True(p.HasExited);}}finally{if(!p.HasExited){p.Kill();p.WaitForExit();}}
            }
        }
        [Test("hotspot")] public static void CancellationStopsChildBeforeReturning(){
            Directory.CreateDirectory("artifacts");string marker=Path.GetFullPath("artifacts/helper-pid.txt");if(File.Exists(marker))File.Delete(marker);
            string script="$PID | Set-Content -LiteralPath '"+marker.Replace("'","''")+"'; Start-Sleep -Seconds 10";
            var cancel=new CancellationTokenSource();var runner=new PowerShellHotspotRunner();
            var operation=runner.RunAsync(Convert.ToBase64String(Encoding.Unicode.GetBytes(script)),cancel.Token);
            var watch=Stopwatch.StartNew();while(!File.Exists(marker)&&watch.ElapsedMilliseconds<5000)Thread.Sleep(25);
            Check.True(File.Exists(marker));int id=int.Parse(File.ReadAllText(marker).Trim());
            try {using(var process=Process.GetProcessById(id)){cancel.Cancel();Check.True(process.HasExited);}}finally{cancel.Cancel();try{operation.GetAwaiter().GetResult();}catch(OperationCanceledException){}}
        }
        [Test("hotspot")] public static void SupportedSuccessAndAlreadyOn(){foreach(var s in new[]{"started","already_on"}) {var r=Service(new FakeHotspotRunner{Output="{\"state\":\""+s+"\"}"}).StartAsync(System.Net.IPAddress.Loopback,CancellationToken.None).GetAwaiter().GetResult();Check.True(r.Success);}}
        [Test("hotspot")] public static void ErrorsNotReportedAsHotspotSuccess(){foreach(var s in new[]{"{\"state\":\"failed\"}","{\"state\":\"unsupported\"}","{\"state\":\"timeout\"}","","not-json","{\"state\":\"whatever\"}"})Check.True(!Service(new FakeHotspotRunner{Output=s}).StartAsync(System.Net.IPAddress.Loopback,CancellationToken.None).GetAwaiter().GetResult().Success);}
        [Test("hotspot")] public static void TimeoutProducesRecoverableResult(){Check.True(!Service(new FakeHotspotRunner{Timeout=true}).StartAsync(System.Net.IPAddress.Loopback,CancellationToken.None).GetAwaiter().GetResult().Success);}
        [Test("hotspot")] public static void CancellationPropagates(){var c=new CancellationTokenSource();c.Cancel();Check.Throws<OperationCanceledException>(()=>Service(new FakeHotspotRunner()).StartAsync(System.Net.IPAddress.Loopback,c.Token).GetAwaiter().GetResult());}
    }
}
