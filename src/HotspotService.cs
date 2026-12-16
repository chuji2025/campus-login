using System; using System.Threading; using System.Threading.Tasks;
using System.Net;
using System.Net.NetworkInformation; using System.Linq;
using System.IO; using System.Text; using System.Reflection; using System.Diagnostics; using System.Collections.Generic; using System.Web.Script.Serialization; using System.ComponentModel;
namespace CampusLogin {
    internal sealed class ProcessCancellation:IDisposable {
        private readonly CancellationTokenRegistration registration;
        public ProcessCancellation(Process process,CancellationToken ct){registration=ct.Register(()=>Stop(process));}
        public static void Stop(Process process){try{if(!process.HasExited){process.Kill();process.WaitForExit(2000);}}catch(InvalidOperationException){}catch(Win32Exception){}}
        public void Dispose(){registration.Dispose();}
    }
    public interface IHotspotRunner { Task<string> RunAsync(string encoded,CancellationToken ct); }
    public sealed class HotspotService:IHotspotService {
        private readonly IHotspotRunner runner;
        private readonly Func<IPAddress,Guid?> resolveAdapter;
        private readonly IWaiter waiter;
        private readonly ActivityLog log;
        public HotspotService(IHotspotRunner runner,ActivityLog log=null):this(runner,FindAdapter,null,log){}
        public HotspotService(IHotspotRunner runner,Func<IPAddress,Guid?> resolver,IWaiter waiter=null,ActivityLog log=null){this.runner=runner;resolveAdapter=resolver;this.waiter=waiter??new NetworkTransport.RealWaiter();this.log=log??ActivityLog.Disabled;}
        private static Guid? FindAdapter(IPAddress address){
            foreach(var adapter in NetworkInterface.GetAllNetworkInterfaces()) if(adapter.GetIPProperties().UnicastAddresses.Any(a=>a.Address.Equals(address))){Guid id;if(Guid.TryParse(adapter.Id,out id))return id;}
            return null;
        }
        public async Task<HotspotResult> StartAsync(IPAddress ip,CancellationToken ct){
            ct.ThrowIfCancellationRequested();
            try {
                var adapterId=resolveAdapter(ip);if(!adapterId.HasValue){log.Hotspot(HotspotReason.AdapterMissing);return Failed("无法识别校园网共享接口，请在 Windows 设置中手动选择。");}
                string script;
                using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("CampusLogin.Hotspot.ps1")) using(var reader=new StreamReader(stream,Encoding.UTF8)) script=reader.ReadToEnd();
                script="$CampusAdapterId='"+adapterId.Value.ToString("D")+"'\n"+script;
                string encoded=Convert.ToBase64String(Encoding.Unicode.GetBytes(script));var budget=Stopwatch.StartNew();
                for(int attempt=0;attempt<11;attempt++) {
                    ct.ThrowIfCancellationRequested();
                    string output=await runner.RunAsync(encoded,ct).ConfigureAwait(false);
                    if(string.IsNullOrWhiteSpace(output)||output.Length>4096){log.Hotspot(HotspotReason.InvalidResponse);return Failed("热点组件未返回有效结果，请在 Windows 设置中检查。");}
                    var value=new JavaScriptSerializer().DeserializeObject(output.Trim()) as Dictionary<string,object>;
                    object state; if(value==null||!value.TryGetValue("state",out state)){log.Hotspot(HotspotReason.InvalidResponse);return Failed("热点组件未返回有效结果，请在 Windows 设置中检查。");}
                    object detail;HotspotReason reason;
                    if(!value.TryGetValue("reason",out detail)||!(detail is string)||!Enum.TryParse((string)detail,out reason)||!Enum.IsDefined(typeof(HotspotReason),reason))reason=HotspotReason.Unknown;
                    object code;int? hresult=value.TryGetValue("hresult",out code)&&code is int?(int?)code:null;
                    log.Hotspot(reason,hresult);
                    switch(state as string) {
                        case "started": return new HotspotResult{Success=true,Message="移动热点已开启。"};
                        case "already_on": return new HotspotResult{Success=true,Message="移动热点已经开启。"};
                        case "timeout": return Failed("开启热点超时，请在 Windows 设置中检查。");
                        case "not_ready":
                            if(!IsTransient(reason))return Failed(FailureMessage(reason));
                            // Poll only the selected campus profile. Never retry policy/radio failures.
                            if(attempt==10||budget.ElapsedMilliseconds>=28000)return Failed("Windows 网络状态尚未就绪，已停止等待；稍后可重新尝试开启热点。");
                            log.Write(ActivityEvent.HotspotWaiting);await waiter.DelayAsync(2000,ct).ConfigureAwait(false);break;
                        default: return Failed(FailureMessage(reason));
                    }
                }
                return Failed("Windows 网络状态尚未就绪，请稍后重试。");
            } catch(OperationCanceledException) { throw; }
            catch(TimeoutException) {log.Hotspot(HotspotReason.Timeout);return Failed("开启热点超时，请在 Windows 设置中检查。"); }
            catch(Exception ex) { if(ex is ArgumentException||ex is InvalidOperationException||ex is IOException||ex is Win32Exception||ex is UnauthorizedAccessException||ex is NetworkInformationException) {log.Hotspot(HotspotReason.Exception,ex.HResult);return Failed("无法启动热点组件，请在 Windows 设置中手动开启。");}throw; }
        }
        private static bool IsTransient(HotspotReason reason){return reason==HotspotReason.ProfileMissing||reason==HotspotReason.NetworkLimitedConnectivity||reason==HotspotReason.OperationInProgress||reason==HotspotReason.InTransition;}
        private static string FailureMessage(HotspotReason reason){
            switch(reason){
                case HotspotReason.WiFiDeviceOff:return "Wi-Fi 开关未开启，请在 Windows 中打开 Wi-Fi 后重试。";
                case HotspotReason.DisabledByGroupPolicy:return "Windows 策略禁止开启移动热点，请检查系统策略。";
                case HotspotReason.DisabledByHardwareLimitation:return "此电脑暂不支持开启热点，请检查无线网卡和驱动。";
                case HotspotReason.DisabledBySystemCapability:return "Windows 未允许热点组件控制 Wi-Fi，请在系统设置中检查。";
                default:return "热点未开启，请在 Windows 设置中检查；具体状态已记录到日志。";
            }
        }
        private static HotspotResult Failed(string message) { return new HotspotResult{Success=false,Message=message}; }
    }
    public sealed class PowerShellHotspotRunner:IHotspotRunner {
        public async Task<string> RunAsync(string encoded,CancellationToken ct) {
            string executable=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),@"WindowsPowerShell\v1.0\powershell.exe");
            if(!File.Exists(executable)) return "{\"state\":\"unsupported\"}";
            using(var process=new Process()) {
                process.StartInfo=new ProcessStartInfo(executable,"-NoLogo -NoProfile -NonInteractive -EncodedCommand "+encoded){UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden,RedirectStandardOutput=true,RedirectStandardError=true};
                ct.ThrowIfCancellationRequested();process.Start();
                using(var cancellation=new ProcessCancellation(process,ct)) {
                var output=process.StandardOutput.ReadToEndAsync(); var error=process.StandardError.ReadToEndAsync(); var clock=Stopwatch.StartNew();
                try {
                    while(!process.HasExited) { ct.ThrowIfCancellationRequested(); if(clock.ElapsedMilliseconds>=15000) throw new TimeoutException(); await Task.Delay(100,ct).ConfigureAwait(false); }
                    ct.ThrowIfCancellationRequested(); await error.ConfigureAwait(false); return await output.ConfigureAwait(false);
                } finally {ProcessCancellation.Stop(process);}
                }
            }
        }
    }
}
