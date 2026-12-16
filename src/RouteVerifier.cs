using System; using System.Net; using System.Net.NetworkInformation; using System.Net.Sockets; using System.Runtime.InteropServices; using System.Linq;
namespace CampusLogin {
    public interface IRouteVerifier { bool Matches(IPAddress source,IPAddress destination); }
    public sealed class WindowsRouteVerifier:IRouteVerifier {
        [DllImport("iphlpapi.dll")] private static extern uint GetBestInterface(uint destination,out uint index);
        public bool Matches(IPAddress source,IPAddress destination) {
            if(source.AddressFamily!=AddressFamily.InterNetwork||destination.AddressFamily!=AddressFamily.InterNetwork)return false;
            try {
                uint outgoing;
                if(GetBestInterface(BitConverter.ToUInt32(destination.GetAddressBytes(),0),out outgoing)!=0)return false;
                foreach(var adapter in NetworkInterface.GetAllNetworkInterfaces()) {
                    var properties=adapter.GetIPProperties();
                    if(properties.UnicastAddresses.Any(a=>a.Address.Equals(source))) {var ipv4=properties.GetIPv4Properties();return ipv4!=null&&(uint)ipv4.Index==outgoing;}
                }
            } catch(NetworkInformationException) {return false;}
            return false;
        }
    }
}
