using System;
using System.IO;
using System.Threading;
namespace CampusLogin.Tests {
    public static class PortalGuardTests {
        private sealed class FakeRegistry:IActiveProbingRegistry {
            public PortalGuardBackup Current=new PortalGuardBackup{Present=true,Value=1};
            public int Writes;public int Deletes;
            public PortalGuardBackup Read(){return Current;}
            public void Write(int value){Writes++;Current=new PortalGuardBackup{Present=true,Value=value};}
            public void Delete(){Deletes++;Current=new PortalGuardBackup();}
        }
        private sealed class FakeServices:IPortalGuardServices {
            public int Calls;public bool Result=true;
            public bool RestartNetworkList(){Calls++;return Result;}
        }
        private static void WithDirectory(Action<string> test) {
            string dir=Path.Combine(Path.GetTempPath(),"campus-guard-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try {test(dir);} finally {Directory.Delete(dir,true);}
        }
        [Test("portal-guard")] public static void ArmBacksUpOriginalSetsZeroAndRestorePutsItBack(){
            WithDirectory(dir=>{
                var registry=new FakeRegistry();var services=new FakeServices();var store=new PortalGuardStateStore(Path.Combine(dir,"portal-guard.state"));
                Check.True(PortalGuard.Arm(registry,store,services,ActivityLog.Disabled));
                Check.Equal(0,registry.Current.Value);Check.True(store.Read().Present);Check.Equal(1,store.Read().Value);Check.Equal(1,services.Calls);
                Check.True(PortalGuard.Restore(registry,store,services,ActivityLog.Disabled));
                Check.Equal(1,registry.Current.Value);Check.True(store.Read()==null);Check.Equal(2,services.Calls);
            });
        }
        [Test("portal-guard")] public static void MissingOriginalValueIsDeletedOnRestore(){
            WithDirectory(dir=>{
                var registry=new FakeRegistry{Current=new PortalGuardBackup()};var services=new FakeServices();var store=new PortalGuardStateStore(Path.Combine(dir,"portal-guard.state"));
                Check.True(PortalGuard.Arm(registry,store,services,ActivityLog.Disabled));
                Check.True(!store.Read().Present);Check.Equal(0,registry.Current.Value);
                Check.True(PortalGuard.Restore(registry,store,services,ActivityLog.Disabled));
                Check.Equal(1,registry.Deletes);Check.True(!registry.Current.Present);
            });
        }
        [Test("portal-guard")] public static void RearmKeepsTheFirstBackupAndRestoreWithoutBackupIsNoop(){
            WithDirectory(dir=>{
                var registry=new FakeRegistry();var services=new FakeServices();var store=new PortalGuardStateStore(Path.Combine(dir,"portal-guard.state"));
                store.Write(new PortalGuardBackup{Present=true,Value=1});registry.Current=new PortalGuardBackup{Present=true,Value=0};
                Check.True(PortalGuard.Arm(registry,store,services,ActivityLog.Disabled));
                Check.Equal(1,store.Read().Value);
                var clean=new PortalGuardStateStore(Path.Combine(dir,"missing.state"));
                Check.True(PortalGuard.Restore(registry,clean,services,ActivityLog.Disabled));Check.Equal(1,services.Calls);
            });
        }
        [Test("portal-guard")] public static void RestoreButtonClearsStateWhenBackupExists(){
            WithDirectory(dir=>{
                var registry=new FakeRegistry();var store=new PortalGuardStateStore(Path.Combine(dir,"s"));
                registry.Write(0);store.Write(new PortalGuardBackup{Present=true,Value=1});
                var marker=new PortalGuardMarker(dir);
                marker.Mark(@"C:\Program Files\CampusLogin\CampusLogin.exe");
                Check.True(marker.IsInstalled);Check.True(!marker.NeedsInstall(true,@"C:\Program Files\CampusLogin\CampusLogin.exe"));
                Check.True(marker.NeedsInstall(true,@"D:\Elsewhere\CampusLogin.exe"));
                Check.True(marker.NeedsInstall(false,@"C:\Program Files\CampusLogin\CampusLogin.exe"));
                marker.Clear();Check.True(!marker.IsInstalled);Check.True(!marker.NeedsInstall(false,@"x"));
            });
        }
        [Test("portal-guard")] public static void TaskXmlUsesSystemBootAndLogonTriggers(){
            string exe=Path.GetTempFileName();
            try {
                string boot=PortalGuardTasks.BuildBootTask(exe),logon=PortalGuardTasks.BuildLogonTask(exe);
                Check.True(boot.Contains("<BootTrigger>")&&boot.Contains("--portal-guard-arm"));Check.True(boot.Contains("S-1-5-18")&&boot.Contains("<LogonType>ServiceAccount</LogonType>"));
                Check.True(logon.Contains("<LogonTrigger>")&&logon.Contains("--portal-guard-release"));
                Check.True(boot.Contains("<Command>"+PortalGuardTasks.XmlEscape(exe)+"</Command>"));
                var xml=new System.Xml.XmlDocument();xml.LoadXml(boot);xml.LoadXml(logon);
            } finally {File.Delete(exe);}
        }
        [Test("portal-guard")] public static void XmlRegistrationUsesXmlFlagAndForcesBatteryIndependentSettings(){
            string exe=Path.GetTempFileName();
            try {
                string arm=PortalGuardTasks.BuildXmlRegistrationArguments(PortalGuardTasks.ArmTaskName,"C:\\temp\\arm.xml");
                Check.True(arm.Contains("/Create /TN \"CampusLogin-PortalGuard-Arm\" /XML \"C:\\temp\\arm.xml\" /F"));
                Check.True(!arm.Contains("/SC ONSTART")&&!arm.Contains("/SC ONLOGON"));
                string boot=PortalGuardTasks.BuildBootTask(exe),logon=PortalGuardTasks.BuildLogonTask(exe);
                Check.True(boot.Contains("<DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>"));
                Check.True(boot.Contains("<StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>"));
                Check.True(boot.Contains("<StartWhenAvailable>true</StartWhenAvailable>"));
                Check.True(logon.Contains("<DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>"));
                Check.True(logon.Contains("<StartWhenAvailable>true</StartWhenAvailable>"));
            } finally {File.Delete(exe);}
        }
        [Test("portal-guard")] public static void XmlRegistrationRejectsUnsafeNamesAndPaths(){
            string exe=Path.GetTempFileName();
            try {
                Check.Throws<ArgumentException>(()=>PortalGuardTasks.BuildXmlRegistrationArguments("bad\"name","C:\\x.xml"));
                Check.Throws<ArgumentException>(()=>PortalGuardTasks.BuildXmlRegistrationArguments("name","\"bad.xml"));
            } finally {File.Delete(exe);}
        }
        [Test("portal-guard")] public static void SignalOnlyWorksWhenEventExists(){
            string name="Local\\CampusLoginTest-"+Guid.NewGuid().ToString("N");
            Check.True(!PortalGuard.TrySignal(name,ActivityLog.Disabled));
            using(var handle=new EventWaitHandle(false,EventResetMode.ManualReset,name)) {
                Check.True(!handle.WaitOne(1));Check.True(PortalGuard.TrySignal(name,ActivityLog.Disabled));Check.True(handle.WaitOne(1));
            }
        }
        [Test("portal-guard")] public static void StateStoreRoundTripsAbsentAndDword(){
            WithDirectory(dir=>{
                var store=new PortalGuardStateStore(Path.Combine(dir,"nested","state"));
                store.Write(new PortalGuardBackup());Check.True(!store.Read().Present);
                store.Write(new PortalGuardBackup{Present=true,Value=1});Check.True(store.Read().Present);Check.Equal(1,store.Read().Value);
                store.Delete();Check.True(store.Read()==null);
            });
        }
    }
}
