using System;
using System.IO;
using System.Linq;
namespace CampusLogin.Tests {
    // A reversible TEST DOUBLE, deliberately not an encryption implementation.
    public sealed class TestProtector:ICredentialProtector {
        public byte[] Protect(byte[] value){return value.Select(b=>(byte)(b^0x5a)).ToArray();}
        public byte[] Unprotect(byte[] value){return Protect(value);}
    }
    public sealed class MemoryStartupStore:IStartupValueStore { public string Value; public bool Blocked; public bool FailWrite; public string Read(){return Value;} public bool IsBlocked{get{return Blocked;}} public void Write(string v){if(FailWrite)throw new UnauthorizedAccessException(); Value=v;Blocked=false;} public void Delete(){Value=null;} }
    public static class ConfigurationTests {
        private static void InDirectory(Action<string> test) { var p=Path.Combine(Path.GetTempPath(),"campus-test-"+Guid.NewGuid().ToString("N")); Directory.CreateDirectory(p); try{test(p);}finally{Directory.Delete(p,true);} }
        [Test("config")] public static void CredentialsRoundTripWithoutPlaintext() { InDirectory(p=>{var s=new ConfigurationStore(p,new TestProtector()); s.Save(new LoginSettings{StudentId="test",Password=" a&+中文 ",Carrier=Carrier.Telecom,EnableHotspot=true}); Check.Equal(" a&+中文 ",s.Load().Password); Check.Equal(Carrier.Telecom,s.Load().Carrier); Check.True(s.Load().EnableHotspot); Check.True(!File.ReadAllText(Path.Combine(p,"config.json")).Contains(" a&+中文 "));}); }
        [Test("config")] public static void MissingConfigShowsFirstRun() { InDirectory(p=>Check.Equal<LoginSettings>(null,new ConfigurationStore(p).Load())); }
        [Test("config")] public static void BrokenConfigNotSilentlyOverwritten() { InDirectory(p=>{string f=Path.Combine(p,"config.json");File.WriteAllText(f,"{broken"); Check.Throws<ConfigurationException>(()=>new ConfigurationStore(p).Load());Check.Equal("{broken",File.ReadAllText(f));}); }
        [Test("config")] public static void InvalidCiphertextIsRecoverable() { InDirectory(p=>{string f=Path.Combine(p,"config.json");File.WriteAllText(f,"{\"SchemaVersion\":1,\"StudentId\":\"x\",\"Carrier\":0,\"EncryptedPassword\":\"AAAA\"}");Check.Throws<ConfigurationException>(()=>new ConfigurationStore(p).Load());}); }
        [Test("config")] public static void SavingTwiceAtomicallyReplacesConfig() { InDirectory(p=>{var store=new ConfigurationStore(p,new TestProtector());var s=new LoginSettings{StudentId="x",Password="first",Carrier=Carrier.Campus};store.Save(s);s.Password="second";store.Save(s);Check.Equal("second",store.Load().Password);Check.Equal(1,Directory.GetFiles(p).Length);}); }
        [Test("platform")] public static void RealUserDpapiRoundTrip() { InDirectory(p=>{var store=new ConfigurationStore(p);store.Save(new LoginSettings{StudentId="test",Password="temporary-dpapi-test",Carrier=Carrier.Campus});Check.Equal("temporary-dpapi-test",store.Load().Password);}); }
        [Test("config")] public static void StartupQuotesChinesePaths() { Check.Equal("\"D:\\校园网 工具\\CampusLogin.exe\" --startup",StartupRegistration.BuildCommand(@"D:\校园网 工具\CampusLogin.exe")); }
        [Test("config")] public static void StartupEnableDisableAndMovedPath() { var memory=new MemoryStartupStore();var s=new StartupRegistration(memory);s.SetEnabled(true,@"D:\old\app.exe");Check.True(s.IsEnabled(@"D:\old\app.exe"));Check.True(!s.IsEnabled(@"D:\new\app.exe"));s.SetEnabled(true,@"D:\new\app.exe");Check.True(s.IsEnabled(@"D:\new\app.exe"));s.SetEnabled(false,@"D:\new\app.exe");Check.Equal<string>(null,memory.Value); }
        [Test("config")] public static void BlockedStartupNotReportedEnabled() { var m=new MemoryStartupStore();var s=new StartupRegistration(m);s.SetEnabled(true,@"D:\app.exe");m.Blocked=true;Check.True(!s.IsEnabled(@"D:\app.exe")); }
        [Test("config")] public static void StartupFailureDoesNotPretendSuccess() { var m=new MemoryStartupStore{FailWrite=true};var s=new StartupRegistration(m);Check.Throws<UnauthorizedAccessException>(()=>s.SetEnabled(true,@"D:\app.exe"));Check.True(!s.IsEnabled(@"D:\app.exe")); }
        [Test("config")] public static void UnsafeStartupPathsRejected() { foreach(string p in new[]{"relative.exe","D:\\bad\"name.exe","D:\\bad\nname.exe"}) Check.Throws<ArgumentException>(()=>StartupRegistration.BuildCommand(p)); }
    }
}
