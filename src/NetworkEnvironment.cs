using System; using System.Net; using System.Net.NetworkInformation; using System.Net.Sockets; using System.Linq;
namespace CampusLogin { public sealed class NetworkEnvironment:INetworkEnvironment {
    private readonly IPAddress server;
    public NetworkEnvironment(CampusProfile profile) { server=IPAddress.Parse(profile.Endpoint.Host); }
    public NetworkChoice FindCampus() {
        try {
            var candidates=NetworkInterface.GetAllNetworkInterfaces()
                .Where(n=>n.OperationalStatus==OperationalStatus.Up && n.NetworkInterfaceType!=NetworkInterfaceType.Loopback)
                .SelectMany(n=>n.GetIPProperties().UnicastAddresses).Select(a=>a.Address)
                .Where(a=>a.AddressFamily==AddressFamily.InterNetwork && a.GetAddressBytes()[0]==10 && a.GetAddressBytes()[1]==160).Distinct().ToArray();
            IPAddress route=null;
            try { using(var socket=new Socket(AddressFamily.InterNetwork,SocketType.Dgram,ProtocolType.Udp)) { socket.Connect(server,801); route=((IPEndPoint)socket.LocalEndPoint).Address; } } catch(SocketException) { }
            return Select(candidates,route);
        } catch(NetworkInformationException) { return new NetworkChoice{Failure=LoginState.MissingNetwork}; }
    }
    public static NetworkChoice Select(IPAddress[] candidates,IPAddress route) {
        if(route!=null && candidates.Contains(route)) return new NetworkChoice{Address=route};
        if(candidates.Length==1) return new NetworkChoice{Address=candidates[0]};
        return new NetworkChoice{Failure=candidates.Length==0?LoginState.MissingNetwork:LoginState.AmbiguousNetwork};
    }
} }
