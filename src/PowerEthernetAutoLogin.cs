using System;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace CampusLogin {
    public interface IConnectionStateSource {
        bool IsPowerConnected();
        bool IsWiredEthernetConnected();
    }

    public enum PowerEthernetDecision { None, Attempt }

    /// <summary>
    /// Cheap local state machine. It never performs network probes itself; it only
    /// answers when an automatic login is allowed: AC power on, a physical Ethernet
    /// link is up and stable, not already online, and not inside a back-off window.
    /// </summary>
    public sealed class PowerEthernetPolicy {
        public readonly int StabilityMilliseconds;
        public readonly int FirstBackoffMilliseconds;
        public readonly int MaxBackoffMilliseconds;
        private long stableSince;
        public bool ConditionsMet { get; private set; }
        public bool Online { get; private set; }
        public bool Halted { get; private set; }
        public bool AttemptInFlight { get; private set; }
        public int Failures { get; private set; }
        public long NextAttemptAt { get; private set; }
        public int Generation { get; private set; }

        public PowerEthernetPolicy() : this(5000,30000,120000) { }
        public PowerEthernetPolicy(int stabilityMilliseconds,int firstBackoffMilliseconds,int maxBackoffMilliseconds) {
            if(stabilityMilliseconds<0||firstBackoffMilliseconds<=0||maxBackoffMilliseconds<firstBackoffMilliseconds) throw new ArgumentOutOfRangeException();
            StabilityMilliseconds=stabilityMilliseconds;FirstBackoffMilliseconds=firstBackoffMilliseconds;MaxBackoffMilliseconds=maxBackoffMilliseconds;
        }
        public void Reset() {
            ConditionsMet=false;Online=false;Halted=false;AttemptInFlight=false;Failures=0;NextAttemptAt=0;stableSince=0;Generation++;
        }
        public PowerEthernetDecision Update(bool powerConnected,bool ethernetConnected,long nowMs,bool allowAttempt) {
            bool met=powerConnected&&ethernetConnected;
            if(!met) {
                if(ConditionsMet||Online||Halted||AttemptInFlight||Failures>0||NextAttemptAt!=0) Reset();
                return PowerEthernetDecision.None;
            }
            if(!ConditionsMet) { ConditionsMet=true;AttemptInFlight=false;stableSince=nowMs;Generation++; }
            if(Online||Halted||AttemptInFlight) return PowerEthernetDecision.None;
            if(nowMs-stableSince<StabilityMilliseconds) return PowerEthernetDecision.None;
            if(nowMs<NextAttemptAt) return PowerEthernetDecision.None;
            if(!allowAttempt) return PowerEthernetDecision.None;
            AttemptInFlight=true;
            return PowerEthernetDecision.Attempt;
        }
        public int CompleteAttempt(LoginResult result,long nowMs,int generation) {
            if(result==null||generation!=Generation) return 0;
            AttemptInFlight=false;
            if(result.State==LoginState.Online) { Online=true;Halted=false;Failures=0;NextAttemptAt=0;return 0; }
            if(result.State==LoginState.Cancelled) return 0;
            if(result.State==LoginState.InvalidCredentials||result.State==LoginState.Rejected) { Halt();return 0; }
            return Backoff(nowMs);
        }
        public void Halt() { AttemptInFlight=false;Halted=true;NextAttemptAt=0; }
        public int Backoff(long nowMs) {
            if(!ConditionsMet) return 0;
            AttemptInFlight=false;Halted=false;Failures++;
            long delay=FirstBackoffMilliseconds;
            for(int i=1;i<Failures&&delay<MaxBackoffMilliseconds;i++) delay*=2;
            if(delay>MaxBackoffMilliseconds) delay=MaxBackoffMilliseconds;
            NextAttemptAt=nowMs+delay;
            return (int)delay;
        }
        public void CancelAttempt(int generation) { if(generation==Generation) AttemptInFlight=false; }
        public void MarkOnline() {
            Online=true;Halted=false;Failures=0;NextAttemptAt=0;AttemptInFlight=false;
        }
        public void Resume(long nowMs) {
            Halted=false;Failures=0;NextAttemptAt=0;AttemptInFlight=false;
            if(ConditionsMet) stableSince=nowMs;
        }
    }

    public sealed class WindowsConnectionStateSource : IConnectionStateSource {
        [StructLayout(LayoutKind.Sequential)]
        private struct SystemPowerStatus {
            public byte ACStatus;
            public byte BatteryFlag;
            public byte BatteryLifePercent;
            public byte SystemStatusFlag;
            public uint BatteryLifeTime;
            public uint BatteryFullLifeTime;
        }

        [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
        internal struct MibIfRow2 {
            public ulong InterfaceLuid;
            public uint InterfaceIndex;
            public Guid InterfaceGuid;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=257)] public string Alias;
            [MarshalAs(UnmanagedType.ByValTStr,SizeConst=257)] public string Description;
            public uint PhysicalAddressLength;
            [MarshalAs(UnmanagedType.ByValArray,SizeConst=32)] public byte[] PhysicalAddress;
            [MarshalAs(UnmanagedType.ByValArray,SizeConst=32)] public byte[] PermanentPhysicalAddress;
            public uint Mtu;
            public uint Type;
            public uint TunnelType;
            public uint MediaType;
            public uint PhysicalMediumType;
            public uint AccessType;
            public uint DirectionType;
            public byte InterfaceAndOperStatusFlags;
            public uint OperStatus;
            public uint AdminStatus;
            public uint MediaConnectState;
            public Guid NetworkGuid;
            public uint ConnectionType;
            public ulong TransmitLinkSpeed;
            public ulong ReceiveLinkSpeed;
            public ulong InOctets;
            public ulong InUcastPkts;
            public ulong InNUcastPkts;
            public ulong InDiscards;
            public ulong InErrors;
            public ulong InUnknownProtos;
            public ulong InUcastOctets;
            public ulong InMulticastOctets;
            public ulong InBroadcastOctets;
            public ulong OutOctets;
            public ulong OutUcastPkts;
            public ulong OutNUcastPkts;
            public ulong OutDiscards;
            public ulong OutErrors;
            public ulong OutUcastOctets;
            public ulong OutMulticastOctets;
            public ulong OutBroadcastOctets;
            public ulong OutQLen;
        }

        [DllImport("kernel32.dll")]
        private static extern bool GetSystemPowerStatus(out SystemPowerStatus status);

        [DllImport("iphlpapi.dll")]
        private static extern uint GetIfEntry2([In,Out] ref MibIfRow2 row);

        internal static int RowSize { get { return Marshal.SizeOf(typeof(MibIfRow2)); } }

        public bool IsPowerConnected() {
            try {
                SystemPowerStatus status;
                if(!GetSystemPowerStatus(out status)) return false;
                return status.ACStatus==1;
            } catch(Exception) { return false; }
        }

        public bool IsWiredEthernetConnected() {
            try {
                foreach(var adapter in NetworkInterface.GetAllNetworkInterfaces()) {
                    if(adapter.NetworkInterfaceType==NetworkInterfaceType.Loopback||adapter.NetworkInterfaceType==NetworkInterfaceType.Tunnel) continue;
                    int index=AdapterIndex(adapter);
                    if(index<=0) continue;
                    if(IsConnectedPhysicalWired(index)) return true;
                }
                return false;
            } catch(Exception) { return false; }
        }

        private static int AdapterIndex(NetworkInterface adapter) {
            try {
                var ipv4=adapter.GetIPProperties().GetIPv4Properties();
                return ipv4==null?0:ipv4.Index;
            } catch(NetworkInformationException) { return 0; }
        }

        private static bool IsConnectedPhysicalWired(int index) {
            try {
                var row=new MibIfRow2();
                row.InterfaceIndex=(uint)index;
                uint result=GetIfEntry2(ref row);
                if(result!=0) return false;
                if((row.InterfaceAndOperStatusFlags&0x01)==0) return false; // HardwareInterface
                if(row.OperStatus!=1||row.AdminStatus!=1||row.MediaConnectState!=1) return false;
                // NdisPhysicalMedium: 14 = 802.3, 17 = WiredWAN, 18 = WiredCoWan
                if(row.PhysicalMediumType!=14&&row.PhysicalMediumType!=17&&row.PhysicalMediumType!=18) return false;
                // IF_TYPE: 71 = IEEE 802.11, 131 = tunnel, 243/244 = WWAN
                if(row.Type==71||row.Type==131||row.Type==243||row.Type==244) return false;
                return true;
            } catch(Exception) { return false; }
        }
    }
}
