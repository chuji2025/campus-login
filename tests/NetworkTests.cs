using System;
using System.Net;
using System.Threading;
namespace CampusLogin.Tests {
    public static class NetworkTests {
        private static LoginResult Run(FakeNetwork n,FakeTransport t,FakeWaiter w,FakeHotspot h,bool startup=false,bool hotspot=false,CancellationToken ct=default(CancellationToken)) {
            return new LoginCoordinator(CampusProfile.Default,n,t,w,h).RunAsync(new LoginSettings{StudentId="test",Password="pass",Carrier=Carrier.Campus,EnableHotspot=hotspot},startup,null,ct).GetAwaiter().GetResult();
        }
        [Test("network")] public static void MultipleAdaptersSelectRouteNotFirst() { var a=IPAddress.Parse("10.160.1.2"); var b=IPAddress.Parse("10.160.2.3"); Check.Equal(b,NetworkEnvironment.Select(new[]{a,b},b).Address); Check.Equal(LoginState.AmbiguousNetwork,NetworkEnvironment.Select(new[]{a,b},null).Failure); }
        [Test("network")] public static void NoAddressDoesNotSubmitPlaceholder() { var t=new FakeTransport(); Check.Equal(LoginState.MissingNetwork,Run(new FakeNetwork{Choice=new NetworkChoice{Failure=LoginState.MissingNetwork}},t,new FakeWaiter(),new FakeHotspot()).State); Check.Equal(0,t.LoginCalls); }
        [Test("network")] public static void StartupWaitHasSixtySecondBudget() { var t=new FakeTransport(); var w=new FakeWaiter(); var r=Run(new FakeNetwork{Choice=new NetworkChoice{Failure=LoginState.MissingNetwork}},t,w,new FakeHotspot(),true); Check.Equal(60000,w.Total); Check.Equal(0,t.LoginCalls); Check.Equal(LoginState.MissingNetwork,r.State); }
        [Test("network")] public static void AlreadyOnlineDoesNotAuthenticate() { var t=new FakeTransport(); t.Probe.Enqueue(true); var h=new FakeHotspot(); Check.Equal(LoginState.Online,Run(new FakeNetwork(),t,new FakeWaiter(),h).State); Check.Equal(0,t.LoginCalls); Check.Equal(0,h.Calls); }
        [Test("network")] public static void LoginAndPostProbeOnline() { var t=new FakeTransport(); t.Probe.Enqueue(false); t.Probe.Enqueue(true); Check.Equal(LoginState.Online,Run(new FakeNetwork(),t,new FakeWaiter(),new FakeHotspot()).State); Check.Equal(1,t.LoginCalls); }
        [Test("network")] public static void PasswordFailureStopsRetries() { var t=new FakeTransport{Reply=new TransportReply{StatusCode=200,Body="{\"result\":0,\"msg\":\"password error\"}"}}; Check.Equal(LoginState.InvalidCredentials,Run(new FakeNetwork(),t,new FakeWaiter(),new FakeHotspot()).State); Check.Equal(1,t.LoginCalls); }
        [Test("network")] public static void TemporaryFailureTriesOnlyThreeTimes() { var t=new FakeTransport{TimeOut=true}; var w=new FakeWaiter(); Check.Equal(LoginState.TemporaryFailure,Run(new FakeNetwork(),t,w,new FakeHotspot()).State); Check.Equal(3,t.LoginCalls); Check.Equal(10000,w.Total); }
        [Test("network")] public static void ServerDelayIsRespected() { var t=new FakeTransport{Reply=new TransportReply{StatusCode=429,ServerRequestedDelay=true}}; Run(new FakeNetwork(),t,new FakeWaiter(),new FakeHotspot()); Check.Equal(1,t.LoginCalls); }
        [Test("network")] public static void CancellationDuringWaitStopsWork() { var c=new CancellationTokenSource(); var t=new FakeTransport(); var w=new FakeWaiter{OnWait=()=>c.Cancel()}; Check.Equal(LoginState.Cancelled,Run(new FakeNetwork{Choice=new NetworkChoice{Failure=LoginState.MissingNetwork}},t,w,new FakeHotspot(),true,false,c.Token).State); Check.Equal(0,t.LoginCalls); }
        [Test("network")] public static void UnverifiedAuthDoesNotStartHotspot() { var h=new FakeHotspot(); Check.Equal(LoginState.AuthenticatedUnverified,Run(new FakeNetwork(),new FakeTransport(),new FakeWaiter(),h,false,true).State); Check.Equal(0,h.Calls); }
        [Test("network")] public static void HotspotFailurePreservesOnlineResult() { var t=new FakeTransport(); t.Probe.Enqueue(true); var h=new FakeHotspot{Success=false}; var r=Run(new FakeNetwork(),t,new FakeWaiter(),h,false,true); Check.Equal(LoginState.Online,r.State); Check.True(!r.Hotspot.Success); Check.Equal(1,h.Calls); }
        [Test("network")] public static void HotspotReceivesVerifiedCampusAddress(){var t=new FakeTransport();t.Probe.Enqueue(true);var h=new FakeHotspot();Run(new FakeNetwork(),t,new FakeWaiter(),h,false,true);Check.Equal(IPAddress.Parse("10.160.1.2"),h.CampusAddress);}
        [Test("network")] public static void CaptiveRedirectNeverPassesProbe() { Check.True(!NetworkTransport.IsProbeSuccess(302,"Microsoft Connect Test")); Check.True(!NetworkTransport.IsProbeSuccess(200,"<html>Login</html>")); Check.True(NetworkTransport.IsProbeSuccess(200,"Microsoft Connect Test")); }
    }
}
