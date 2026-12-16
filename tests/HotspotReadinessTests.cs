using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
namespace CampusLogin.Tests {
    public static class HotspotReadinessTests {
        private sealed class SequenceRunner:IHotspotRunner {
            public readonly Queue<string> Replies=new Queue<string>(); public int Calls;
            public Task<string> RunAsync(string encoded,CancellationToken ct){ct.ThrowIfCancellationRequested();Calls++;return Task.FromResult(Replies.Count>1?Replies.Dequeue():Replies.Peek());}
        }
        private static HotspotService Service(SequenceRunner runner,FakeWaiter waiter,ActivityLog log=null){return new HotspotService(runner,ip=>new Guid("11111111-2222-3333-4444-555555555555"),waiter,log);}
        [Test("hotspot-readiness")] public static void MissingProfileBecomingAvailableAllowsHotspotToStart() {
            var runner=new SequenceRunner();var waiter=new FakeWaiter();
            runner.Replies.Enqueue("{\"state\":\"not_ready\",\"reason\":\"ProfileMissing\"}");runner.Replies.Enqueue("{\"state\":\"started\",\"reason\":\"Success\"}");
            Check.True(Service(runner,waiter).StartAsync(IPAddress.Loopback,CancellationToken.None).GetAwaiter().GetResult().Success);
            Check.Equal(2,runner.Calls);Check.Equal(2000,waiter.Total);
        }
        [Test("hotspot-readiness")] public static void NetworkLimitedConnectivityIsRetriedWithinBudget() {
            var runner=new SequenceRunner();var waiter=new FakeWaiter();
            runner.Replies.Enqueue("{\"state\":\"not_ready\",\"reason\":\"NetworkLimitedConnectivity\"}");
            var result=Service(runner,waiter).StartAsync(IPAddress.Loopback,CancellationToken.None).GetAwaiter().GetResult();
            Check.True(!result.Success);Check.Equal(11,runner.Calls);Check.Equal(20000,waiter.Total);
            Check.True(result.Message.Contains("网络状态"));
        }
        [Test("hotspot-readiness")] public static void CancellationDuringReadinessWaitStopsFurtherAttempts() {
            var runner=new SequenceRunner();var cancelled=new CancellationTokenSource();var waiter=new FakeWaiter{OnWait=()=>cancelled.Cancel()};
            runner.Replies.Enqueue("{\"state\":\"not_ready\",\"reason\":\"ProfileMissing\"}");
            Check.Throws<OperationCanceledException>(()=>Service(runner,waiter).StartAsync(IPAddress.Loopback,cancelled.Token).GetAwaiter().GetResult());
            Check.Equal(1,runner.Calls);
        }
        [Test("hotspot-readiness")] public static void RadioOffAndPolicyFailuresAreNotRetried() {
            foreach(string reason in new[]{"WiFiDeviceOff","DisabledByGroupPolicy"}) {
                var runner=new SequenceRunner();var waiter=new FakeWaiter();
                runner.Replies.Enqueue("{\"state\":\"failed\",\"reason\":\""+reason+"\"}");
                var result=Service(runner,waiter).StartAsync(IPAddress.Loopback,CancellationToken.None).GetAwaiter().GetResult();
                Check.True(!result.Success);Check.Equal(1,runner.Calls);Check.Equal(0,waiter.Total);
                Check.True(result.Message.Contains(reason=="WiFiDeviceOff"?"Wi-Fi":"策略"));
            }
        }
        [Test("hotspot-readiness")] public static void DiagnosticKeepsKnownErrorCodeAndOmitsArbitraryHelperText() {
            string dir=Path.Combine(Path.GetTempPath(),"campus-hotspot-log-"+Guid.NewGuid().ToString("N"));
            try {
                var runner=new SequenceRunner();var waiter=new FakeWaiter();
                runner.Replies.Enqueue("{\"state\":\"failed\",\"reason\":\"Exception\",\"hresult\":-2147024891,\"message\":\"SECRET_PASSWORD\"}");
                Service(runner,waiter,new ActivityLog(dir,true)).StartAsync(IPAddress.Loopback,CancellationToken.None).GetAwaiter().GetResult();
                string text=File.ReadAllText(Path.Combine(dir,"startup.log"));
                Check.True(text.Contains("Exception"));Check.True(text.Contains("80070005"));Check.True(!text.Contains("SECRET_PASSWORD"));
                runner.Replies.Clear();runner.Replies.Enqueue("{\"state\":\"not_ready\",\"reason\":\"PRIVATE_ACCOUNT\"}");
                var result=Service(runner,waiter,new ActivityLog(dir,true)).StartAsync(IPAddress.Loopback,CancellationToken.None).GetAwaiter().GetResult();
                Check.True(!result.Success);Check.Equal(2,runner.Calls);Check.Equal(0,waiter.Total);
                Check.True(!File.ReadAllText(Path.Combine(dir,"startup.log")).Contains("PRIVATE_ACCOUNT"));
            } finally {if(Directory.Exists(dir))Directory.Delete(dir,true);}
        }
    }
}
