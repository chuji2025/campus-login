using System; using System.Net; using System.Threading; using System.Threading.Tasks; using System.IO; using System.Text;
namespace CampusLogin { public sealed class NetworkTransport:ILoginTransport {
    public static bool IsProbeSuccess(int code,string body) { return code==200 && body=="Microsoft Connect Test"; }
    public async Task<bool> IsOnlineAsync(IPAddress ip,CancellationToken ct) {
        try { var reply=await SendAsync(new Uri("http://www.msftconnecttest.com/connecttest.txt"),ip,3000,ct).ConfigureAwait(false); return IsProbeSuccess(reply.StatusCode,reply.Body); }
        catch(OperationCanceledException) { ct.ThrowIfCancellationRequested(); return false; }
        catch(WebException) { return false; } catch(TimeoutException) { return false; } catch(IOException) { return false; }
    }
    public Task<TransportReply> LoginAsync(Uri uri,IPAddress ip,CancellationToken ct) { return SendAsync(uri,ip,8000,ct); }
    public static async Task<TransportReply> SendAsync(Uri uri,IPAddress localAddress,int timeoutMs,CancellationToken ct,IRouteVerifier routeVerifier=null) {
        ct.ThrowIfCancellationRequested();
        var request=(HttpWebRequest)WebRequest.Create(uri);
        request.Proxy=null; request.AllowAutoRedirect=false; request.KeepAlive=false;
        request.UserAgent="CampusLogin/1.0"; request.Timeout=timeoutMs; request.ReadWriteTimeout=timeoutMs;
        var verifier=routeVerifier??new WindowsRouteVerifier(); IPAddress connectedAddress=null;
        request.ServicePoint.BindIPEndPointDelegate=(point,remote,retry)=>{
            if(!verifier.Matches(localAddress,remote.Address))throw new WebException("Outgoing route is not the selected campus adapter.");
            connectedAddress=remote.Address;return new IPEndPoint(localAddress,0);
        };
        using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct)) {
            timeout.CancelAfter(timeoutMs);
            using(timeout.Token.Register(request.Abort)) {
                try {
                    HttpWebResponse response;
                    try { response=(HttpWebResponse)await request.GetResponseAsync().ConfigureAwait(false); }
                    catch(WebException ex) { response=ex.Response as HttpWebResponse; if(response==null) throw; }
                    using(response) {
                        string body;
                        using(var stream=response.GetResponseStream()) using(var reader=new StreamReader(stream,Encoding.UTF8,true)) {
                            var buffer=new char[4096]; var text=new StringBuilder(); int read;
                            while((read=await reader.ReadAsync(buffer,0,buffer.Length).ConfigureAwait(false))>0) {
                                timeout.Token.ThrowIfCancellationRequested(); text.Append(buffer,0,read);
                                if(text.Length>65536) throw new InvalidDataException("Response exceeds size limit.");
                            }
                            body=text.ToString();
                        }
                        if(connectedAddress==null||!verifier.Matches(localAddress,connectedAddress))throw new WebException("Outgoing route changed.");
                        return new TransportReply{StatusCode=(int)response.StatusCode,Body=body,ServerRequestedDelay=!string.IsNullOrEmpty(response.Headers["Retry-After"])};
                    }
                } catch(Exception ex) {
                    if(ct.IsCancellationRequested) throw new OperationCanceledException(ct);
                    if(timeout.IsCancellationRequested) throw new TimeoutException("Request timed out.");
                    if(ex is WebException||ex is IOException||ex is OperationCanceledException) throw;
                    throw;
                }
            }
        }
    }
    public sealed class RealWaiter:IWaiter { public Task DelayAsync(int ms,CancellationToken ct) { return Task.Delay(ms,ct); } }
} }
