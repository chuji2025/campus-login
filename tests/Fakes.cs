using System;
using System.Collections.Generic;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
namespace CampusLogin.Tests {
    public sealed class FakeNetwork:INetworkEnvironment {
        public NetworkChoice Choice=new NetworkChoice{Address=IPAddress.Parse("10.160.1.2")};
        public NetworkChoice FindCampus() { return Choice; }
    }
    public sealed class FakeTransport:ILoginTransport {
        public Queue<bool> Probe=new Queue<bool>(); public int LoginCalls; public bool TimeOut;
        public TransportReply Reply=new TransportReply{StatusCode=200,Body="{\"result\":1}"};
        public Task<bool> IsOnlineAsync(IPAddress ip,CancellationToken ct) { ct.ThrowIfCancellationRequested(); return Task.FromResult(Probe.Count==0 ? false : Probe.Dequeue()); }
        public Task<TransportReply> LoginAsync(Uri uri,IPAddress ip,CancellationToken ct) { ct.ThrowIfCancellationRequested(); LoginCalls++; if(TimeOut) throw new TimeoutException(); return Task.FromResult(Reply); }
    }
    public sealed class FakeWaiter:IWaiter { public int Total; public Action OnWait; public Task DelayAsync(int ms,CancellationToken ct) { Total+=ms; if(OnWait!=null) OnWait(); ct.ThrowIfCancellationRequested(); return Task.FromResult(0); } }
    public sealed class FakeHotspot:IHotspotService { public IPAddress CampusAddress; public int Calls; public bool Success=true; public Task<HotspotResult> StartAsync(IPAddress ip,CancellationToken ct) { CampusAddress=ip;Calls++; return Task.FromResult(new HotspotResult{Success=Success,Message=Success?"已开启热点":"热点不可用"}); } }
}
