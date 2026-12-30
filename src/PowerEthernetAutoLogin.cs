using System;
using System.Globalization;
using System.IO;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;

namespace CampusLogin {
    public interface IConnectionStateSource {
        bool IsPowerConnected();
        bool IsWiredEthernetConnected();
    }

    /// <summary>
    /// Small persisted state for the event-driven login. Each Windows event starts a
    /// short-lived process that reads this, decides whether a probe is allowed, and
    /// writes back Online / Halted / Failure count. Any condition loss clears it.
    /// </summary>
    public sealed class PowerEthernetEventState {
        public bool Online;
        public bool Halted;
        public int Failures;
    }

    public sealed class PowerEthernetEventStateStore {
        private readonly string path;
        public PowerEthernetEventStateStore(string path) { this.path = path; }
        public string FilePath { get { return path; } }
        public PowerEthernetEventState Read() {
            try {
                if (!File.Exists(path)) return null;
                var state = new PowerEthernetEventState();
                foreach (string raw in File.ReadAllLines(path, Encoding.UTF8)) {
                    int split = raw.IndexOf('=');
                    if (split <= 0) continue;
                    string key = raw.Substring(0, split), value = raw.Substring(split + 1);
                    if (key == "online") state.Online = value == "1";
                    else if (key == "halted") state.Halted = value == "1";
                    else if (key == "failures") state.Failures = int.Parse(value, CultureInfo.InvariantCulture);
                }
                return state;
            } catch (Exception) { return null; }
        }
        public void Write(PowerEthernetEventState state) {
            string directory = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);
            File.WriteAllText(path,
                "online=" + (state.Online ? "1" : "0") + Environment.NewLine +
                "halted=" + (state.Halted ? "1" : "0") + Environment.NewLine +
                "failures=" + state.Failures.ToString(CultureInfo.InvariantCulture) + Environment.NewLine,
                new UTF8Encoding(false));
        }
        public void Clear() { try { if (File.Exists(path)) File.Delete(path); } catch (Exception) { } }
    }

    public static class PowerEthernetEventPolicy {
        public const int DefaultStabilityMilliseconds = 5000;

        public static bool ShouldAttempt(bool powerConnected, bool ethernetConnected, PowerEthernetEventState state) {
            if (!(powerConnected && ethernetConnected)) return false;
            if (state != null && (state.Online || state.Halted)) return false;
            return true;
        }

        public static PowerEthernetEventState AfterResult(PowerEthernetEventState previous, LoginState result) {
            if (result == LoginState.Online) return new PowerEthernetEventState { Online = true };
            if (result == LoginState.Cancelled) return previous ?? new PowerEthernetEventState();
            if (result == LoginState.InvalidCredentials || result == LoginState.Rejected) return new PowerEthernetEventState { Halted = true };
            return new PowerEthernetEventState { Failures = (previous == null ? 0 : previous.Failures) + 1 };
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

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        internal struct MibIfRow2 {
            public ulong InterfaceLuid;
            public uint InterfaceIndex;
            public Guid InterfaceGuid;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 257)] public string Alias;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 257)] public string Description;
            public uint PhysicalAddressLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public byte[] PhysicalAddress;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public byte[] PermanentPhysicalAddress;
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
        private static extern uint GetIfEntry2([In, Out] ref MibIfRow2 row);

        internal static int RowSize { get { return Marshal.SizeOf(typeof(MibIfRow2)); } }

        public bool IsPowerConnected() {
            try {
                SystemPowerStatus status;
                if (!GetSystemPowerStatus(out status)) return false;
                return status.ACStatus == 1;
            } catch (Exception) { return false; }
        }

        public bool IsWiredEthernetConnected() {
            try {
                foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces()) {
                    if (adapter.NetworkInterfaceType == NetworkInterfaceType.Loopback || adapter.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    int index = AdapterIndex(adapter);
                    if (index <= 0) continue;
                    if (IsConnectedPhysicalWired(index)) return true;
                }
                return false;
            } catch (Exception) { return false; }
        }

        private static int AdapterIndex(NetworkInterface adapter) {
            try {
                var ipv4 = adapter.GetIPProperties().GetIPv4Properties();
                return ipv4 == null ? 0 : ipv4.Index;
            } catch (NetworkInformationException) { return 0; }
        }

        private static bool IsConnectedPhysicalWired(int index) {
            try {
                var row = new MibIfRow2();
                row.InterfaceIndex = (uint)index;
                uint result = GetIfEntry2(ref row);
                if (result != 0) return false;
                if ((row.InterfaceAndOperStatusFlags & 0x01) == 0) return false; // HardwareInterface
                if (row.OperStatus != 1 || row.AdminStatus != 1 || row.MediaConnectState != 1) return false;
                // NdisPhysicalMedium: 14 = 802.3, 17 = WiredWAN, 18 = WiredCoWan
                if (row.PhysicalMediumType != 14 && row.PhysicalMediumType != 17 && row.PhysicalMediumType != 18) return false;
                // IF_TYPE: 71 = IEEE 802.11, 131 = tunnel, 243/244 = WWAN
                if (row.Type == 71 || row.Type == 131 || row.Type == 243 || row.Type == 244) return false;
                return true;
            } catch (Exception) { return false; }
        }
    }
}
