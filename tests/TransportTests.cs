using System; using System.IO; using System.Net; using System.Net.Sockets; using System.Text; using System.Threading; using System.Threading.Tasks;
namespace CampusLogin.Tests {
    public static class TransportTests {
        private sealed class DeniedRoute:IRouteVerifier {public bool Matches(IPAddress source,IPAddress destination){return false;}}
        [Test("transport")] public static void DifferentOutgoingRouteIsRejected(){
            var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();
            try {var uri=new Uri("http://127.0.0.1:"+((IPEndPoint)listener.LocalEndpoint).Port+"/");Check.Throws<WebException>(()=>NetworkTransport.SendAsync(uri,IPAddress.Loopback,500,CancellationToken.None,new DeniedRoute()).GetAwaiter().GetResult());Check.True(!listener.Pending());} finally{listener.Stop();}
        }
        private static void WithServer(string response,Action<Uri> test) {
            var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();
            var uri=new Uri("http://127.0.0.1:"+((IPEndPoint)listener.LocalEndpoint).Port+"/");
            var task=Task.Run(async()=>{using(var client=await listener.AcceptTcpClientAsync())using(var stream=client.GetStream()) {
                using(var reader=new StreamReader(stream,Encoding.ASCII,false,1024,true)){string line;while((line=await reader.ReadLineAsync())!=null&&line.Length!=0){}}
                byte[] bytes=Encoding.UTF8.GetBytes(response);await stream.WriteAsync(bytes,0,bytes.Length);
            }});
            try{test(uri);task.GetAwaiter().GetResult();}finally{listener.Stop();}
        }
        [Test("transport")] public static void RealHttpResponseReadAndRedirectNotFollowed() {
            WithServer("HTTP/1.1 302 Found\r\nLocation: http://127.0.0.1:1/\r\nContent-Length: 0\r\nConnection: close\r\n\r\n",uri=>Check.Equal(302,NetworkTransport.SendAsync(uri,IPAddress.Loopback,2000,CancellationToken.None).GetAwaiter().GetResult().StatusCode));
        }
        [Test("transport")] public static void RealHttpErrorBodyAndRetryHeaderRead() {
            WithServer("HTTP/1.1 429 Too Many Requests\r\nRetry-After: 60\r\nContent-Length: 4\r\nConnection: close\r\n\r\nwait",uri=>{var r=NetworkTransport.SendAsync(uri,IPAddress.Loopback,2000,CancellationToken.None).GetAwaiter().GetResult();Check.Equal(429,r.StatusCode);Check.Equal("wait",r.Body);Check.True(r.ServerRequestedDelay);});
        }
        [Test("transport")] public static void CancellationBeforeRequestCreatesNoConnection() {var c=new CancellationTokenSource();c.Cancel();Check.Throws<OperationCanceledException>(()=>NetworkTransport.SendAsync(new Uri("http://127.0.0.1:1/"),IPAddress.Loopback,100,c.Token).GetAwaiter().GetResult());}
        [Test("transport")] public static void TimeoutAlsoBoundsStalledResponseBody() {
            var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();
            var uri=new Uri("http://127.0.0.1:"+((IPEndPoint)listener.LocalEndpoint).Port+"/");
            var server=Task.Run(async()=>{using(var client=await listener.AcceptTcpClientAsync())using(var stream=client.GetStream()) {
                using(var reader=new StreamReader(stream,Encoding.ASCII,false,1024,true)){string line;while((line=await reader.ReadLineAsync())!=null&&line.Length!=0){}}
                byte[] bytes=Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Length: 100\r\n\r\nx");await stream.WriteAsync(bytes,0,bytes.Length);await Task.Delay(600);
            }});
            try{Check.Throws<TimeoutException>(()=>NetworkTransport.SendAsync(uri,IPAddress.Loopback,150,CancellationToken.None).GetAwaiter().GetResult());server.GetAwaiter().GetResult();}finally{listener.Stop();}
        }
    }
}
