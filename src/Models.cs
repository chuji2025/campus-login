using System;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
namespace CampusLogin {
    public enum Carrier { Campus, Mobile, Unicom, Telecom }
    public enum StartupWindowMode { Silent, OnLoginFailure, Always }
    public enum LoginState { Online, AuthenticatedUnverified, MissingNetwork, AmbiguousNetwork, InvalidCredentials, Rejected, TemporaryFailure, UnknownResponse, Cancelled }
    public sealed class LoginSettings {
        public string StudentId; public string Password; public Carrier Carrier;
        public bool AutoStart; public bool EnableHotspot;
        public StartupWindowMode WindowMode;
        public int StartupHotspotDelaySeconds=30;
        public bool AutoConnectOnPowerAndEthernet;
    }
    public sealed class LoginResult {
        public LoginState State; public string Message; public HotspotResult Hotspot;
        public static LoginResult Of(LoginState state,string message) { return new LoginResult { State=state,Message=message }; }
    }
    public sealed class HotspotResult { public bool Success; public string Message; }
    public enum HotspotReason {
        Unknown, Success, AlreadyOn, ProfileMissing, None, LocalAccess, ConstrainedInternetAccess,
        NetworkLimitedConnectivity, OperationInProgress, InTransition, WiFiDeviceOff, BluetoothDeviceOff,
        MobileBroadbandDeviceOff, DisabledByGroupPolicy, DisabledByHardwareLimitation, DisabledByOperator,
        DisabledBySku, DisabledByRequiredAppNotInstalled, DisabledDueToUnknownCause, DisabledBySystemCapability,
        EntitlementCheckTimeout, EntitlementCheckFailure, RadioRestriction, BandInterference,
        Exception, Timeout, AdapterMissing, InvalidResponse
    }
    public sealed class NetworkChoice { public IPAddress Address; public LoginState Failure; }
    public sealed class TransportReply { public int StatusCode; public string Body; public bool ServerRequestedDelay; }
    public sealed class CampusProfile {
        public Uri Endpoint; public string AcIp; public string AcName;
        public static CampusProfile Default { get { return new CampusProfile { Endpoint=new Uri("http://10.160.63.9:801/eportal/"),AcIp="221.178.235.146",AcName="JSSUZ-MC-CMNET-BRAS-KEDA_ME60X8" }; } }
    }
    public interface INetworkEnvironment { NetworkChoice FindCampus(); }
    public interface ILoginTransport {
        Task<bool> IsOnlineAsync(IPAddress localAddress,CancellationToken ct);
        Task<TransportReply> LoginAsync(Uri request,IPAddress localAddress,CancellationToken ct);
    }
    public interface IWaiter { Task DelayAsync(int milliseconds,CancellationToken ct); }
    public interface IHotspotService { Task<HotspotResult> StartAsync(IPAddress campusAddress,CancellationToken ct); }
}
