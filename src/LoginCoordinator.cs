using System; using System.Threading; using System.Threading.Tasks; using System.Net; using System.IO;
namespace CampusLogin { public sealed class LoginCoordinator {
    private readonly CampusProfile profile; private readonly INetworkEnvironment network; private readonly ILoginTransport transport; private readonly IWaiter waiter; private readonly IHotspotService hotspot;
    private readonly ActivityLog log;
    public LoginCoordinator(CampusProfile p,INetworkEnvironment n,ILoginTransport t,IWaiter w,IHotspotService h,ActivityLog log=null) { profile=p;network=n;transport=t;waiter=w;hotspot=h;this.log=log??ActivityLog.Disabled; }
    public async Task<LoginResult> RunAsync(LoginSettings settings,bool startup,IProgress<string> progress,CancellationToken ct) {
        AccountRules.Validate(settings);
        try {
            ct.ThrowIfCancellationRequested(); Report(progress,"正在查找校园网…");
            log.Write(ActivityEvent.FindingNetwork);
            NetworkChoice choice=network.FindCampus(); int waited=0;
            while(startup && choice.Address==null && choice.Failure==LoginState.MissingNetwork && waited<60000) {
                Report(progress,"等待校园网就绪…（"+(waited/1000)+"/60 秒）");
                log.Write(ActivityEvent.WaitingForNetwork);
                await waiter.DelayAsync(5000,ct).ConfigureAwait(false); waited+=5000; choice=network.FindCampus();
            }
            if(choice.Address==null) {log.Write(ActivityEvent.NetworkUnavailable);return LoginResult.Of(choice.Failure,choice.Failure==LoginState.AmbiguousNetwork?"检测到多个校园网接口，请暂时断开多余网卡或 VPN 后重试。":"未找到校园网，请连接学校网络后重试。");}
            log.Write(ActivityEvent.NetworkSelected);
            Report(progress,"正在检查联网状态…");
            if(await CheckOnlineAsync(choice.Address,ct).ConfigureAwait(false)) return await FinishOnline(settings,choice.Address,startup,progress,ct).ConfigureAwait(false);
            LoginResult result=LoginResult.Of(LoginState.TemporaryFailure,"暂时无法连接认证服务器，请稍后重试。");
            for(int attempt=0;attempt<3;attempt++) {
                ct.ThrowIfCancellationRequested(); Report(progress,"正在登录校园网…（"+(attempt+1)+"/3）");
                bool retry=false;
                try {
                    string callback="cb"+Guid.NewGuid().ToString("N");
                    log.Write(ActivityEvent.AuthenticationStarted);
                    var reply=await transport.LoginAsync(PortalProtocol.CreateRequest(profile,settings,choice.Address,callback),choice.Address,ct).ConfigureAwait(false);
                    log.Write(ActivityEvent.AuthenticationResponse);
                    if(reply.StatusCode==429 && reply.ServerRequestedDelay) return LoginResult.Of(LoginState.TemporaryFailure,"服务器要求等待，请稍后再试。");
                    retry=reply.StatusCode==408||reply.StatusCode==429||reply.StatusCode>=500;
                    if(!retry) {
                        if(reply.StatusCode!=200) return LoginResult.Of(LoginState.Rejected,"认证服务返回异常，请在学校认证页面查看情况。");
                        result=PortalProtocol.Parse(reply.Body,callback);
                        if(result.State==LoginState.InvalidCredentials) return result;
                        if(result.State==LoginState.AuthenticatedUnverified) {log.Write(ActivityEvent.VerificationWaiting);await waiter.DelayAsync(2000,ct).ConfigureAwait(false);}
                        if(await CheckOnlineAsync(choice.Address,ct).ConfigureAwait(false)) return await FinishOnline(settings,choice.Address,startup,progress,ct).ConfigureAwait(false);
                        return result;
                    }
                } catch(InvalidDataException ex) {log.Failure(ActivityEvent.AuthenticationFailed,ex);return LoginResult.Of(LoginState.UnknownResponse,"认证服务器响应异常，请稍后重试。"); }
                catch(WebException ex) {log.Failure(ActivityEvent.AuthenticationFailed,ex);retry=true;} catch(TimeoutException ex) {log.Failure(ActivityEvent.AuthenticationFailed,ex);retry=true;} catch(IOException ex) {log.Failure(ActivityEvent.AuthenticationFailed,ex);retry=true;}
                if(retry && attempt<2) {log.Write(ActivityEvent.RetryWaiting);await waiter.DelayAsync(5000,ct).ConfigureAwait(false);}
            }
            return LoginResult.Of(LoginState.TemporaryFailure,"暂时无法连接认证服务器，已停止重试。请检查网络后再试。");
        } catch(OperationCanceledException) { return LoginResult.Of(LoginState.Cancelled,"登录已取消。"); }
    }
    private async Task<bool> CheckOnlineAsync(IPAddress address,CancellationToken ct) {
        log.Write(ActivityEvent.ProbeStarted);
        bool online=await transport.IsOnlineAsync(address,ct).ConfigureAwait(false);
        log.Write(online?ActivityEvent.ProbeOnline:ActivityEvent.ProbeOffline);
        return online;
    }
    private async Task<LoginResult> FinishOnline(LoginSettings settings,IPAddress campusAddress,bool startup,IProgress<string> progress,CancellationToken ct) {
        var result=LoginResult.Of(LoginState.Online,"已联网，可以使用校园网。");
        if(settings.EnableHotspot) {
            if(startup&&settings.StartupHotspotDelaySeconds>0) {
                Report(progress,"已联网，等待 "+settings.StartupHotspotDelaySeconds+" 秒后开启移动热点…");
                log.HotspotDelay(settings.StartupHotspotDelaySeconds);log.Write(ActivityEvent.HotspotDelayWaiting);
                await waiter.DelayAsync(settings.StartupHotspotDelaySeconds*1000,ct).ConfigureAwait(false);
            }
            ct.ThrowIfCancellationRequested();
            Report(progress,"已联网，正在开启移动热点…");log.Write(ActivityEvent.HotspotStarted);result.Hotspot=await hotspot.StartAsync(campusAddress,ct).ConfigureAwait(false);log.Write(result.Hotspot.Success?ActivityEvent.HotspotSucceeded:ActivityEvent.HotspotFailed);
        }
        return result;
    }
    private static void Report(IProgress<string> progress,string message) { if(progress!=null) progress.Report(message); }
} }
