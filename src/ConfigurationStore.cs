using System;
using System.IO;
using System.Text;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
namespace CampusLogin {
    public interface ICredentialProtector { byte[] Protect(byte[] value); byte[] Unprotect(byte[] value); }
    public sealed class DpapiCredentialProtector:ICredentialProtector {
        public byte[] Protect(byte[] value){return ProtectedData.Protect(value,null,DataProtectionScope.CurrentUser);}
        public byte[] Unprotect(byte[] value){return ProtectedData.Unprotect(value,null,DataProtectionScope.CurrentUser);}
    }
    public sealed class ConfigurationException:Exception { public ConfigurationException(string message):base(message){} }
    public sealed class ConfigurationStore {
        private readonly string directory;
        private readonly ICredentialProtector protector;
        public string Directory { get { return directory; } }
        public static string DefaultDirectory { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CampusLogin"); } }
        public ConfigurationStore(string directory):this(directory,new DpapiCredentialProtector()) { }
        public ConfigurationStore(string directory,ICredentialProtector protector) { this.directory=directory; this.protector=protector; }
        public sealed class StoredSettings {
            public int SchemaVersion {get;set;} public string StudentId {get;set;} public int Carrier {get;set;}
            public string EncryptedPassword {get;set;} public bool AutoStart {get;set;} public bool EnableHotspot {get;set;}
            public int WindowMode {get;set;}
            public int? StartupHotspotDelaySeconds {get;set;}
            public bool? AutoConnectOnPowerAndEthernet {get;set;}
        }
        public LoginSettings Load(){
            string file=Path.Combine(directory,"config.json"); if(!File.Exists(file)) return null;
            try {
                if(new FileInfo(file).Length>65536) throw new FormatException();
                var stored=new JavaScriptSerializer().Deserialize<StoredSettings>(File.ReadAllText(file,Encoding.UTF8));
                if(stored==null||stored.SchemaVersion!=1||!Enum.IsDefined(typeof(Carrier),stored.Carrier)||!Enum.IsDefined(typeof(StartupWindowMode),stored.WindowMode)) throw new FormatException();
                var clear=protector.Unprotect(Convert.FromBase64String(stored.EncryptedPassword));
                try {
                    var s=new LoginSettings{StudentId=stored.StudentId,Carrier=(Carrier)stored.Carrier,Password=Encoding.UTF8.GetString(clear),AutoStart=stored.AutoStart,EnableHotspot=stored.EnableHotspot,WindowMode=(StartupWindowMode)stored.WindowMode,StartupHotspotDelaySeconds=stored.StartupHotspotDelaySeconds??30,AutoConnectOnPowerAndEthernet=stored.AutoConnectOnPowerAndEthernet??true};
                    AccountRules.Validate(s); return s;
                } finally { Array.Clear(clear,0,clear.Length); }
            } catch(Exception ex) {
                if(ex is IOException||ex is UnauthorizedAccessException||ex is ArgumentException||ex is InvalidOperationException||ex is FormatException||ex is CryptographicException)
                    throw new ConfigurationException("无法读取此电脑上的登录设置。请重新填写并保存；原配置尚未更改。");
                throw;
            }
        }
        public void Save(LoginSettings settings){
            AccountRules.Validate(settings);
            byte[] clear=Encoding.UTF8.GetBytes(settings.Password); string cipher;
            try { cipher=Convert.ToBase64String(protector.Protect(clear)); }
            catch(CryptographicException) { throw new ConfigurationException("Windows 无法加密密码，请在正常登录的 Windows 用户桌面中运行软件。未保存明文密码。"); }
            finally { Array.Clear(clear,0,clear.Length); }
            var stored=new StoredSettings{SchemaVersion=1,StudentId=settings.StudentId,Carrier=(int)settings.Carrier,EncryptedPassword=cipher,AutoStart=settings.AutoStart,EnableHotspot=settings.EnableHotspot,WindowMode=(int)settings.WindowMode,StartupHotspotDelaySeconds=settings.StartupHotspotDelaySeconds,AutoConnectOnPowerAndEthernet=settings.AutoConnectOnPowerAndEthernet};
            System.IO.Directory.CreateDirectory(directory);
            string target=Path.Combine(directory,"config.json"), temp=Path.Combine(directory,Guid.NewGuid().ToString("N")+".tmp");
            try {
                byte[] json=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(stored));
                using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) { stream.Write(json,0,json.Length); stream.Flush(true); }
                if(File.Exists(target)) File.Replace(temp,target,null); else File.Move(temp,target);
            } finally { if(File.Exists(temp)) File.Delete(temp); }
        }
    }
}
