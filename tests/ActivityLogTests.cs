using System;
using System.IO;
namespace CampusLogin.Tests {
    public static class ActivityLogTests {
        private static void InDirectory(Action<string> action) {
            string dir=Path.Combine(Path.GetTempPath(),"campus-log-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try { action(dir); } finally { Directory.Delete(dir,true); }
        }
        [Test("diagnostics")] public static void FailureReportOmitsExceptionMessageAndCredentials() {
            InDirectory(dir=>{
                var log=new ActivityLog(dir,true);
                log.Write(ActivityEvent.ProcessStarted);
                log.Failure(ActivityEvent.AuthenticationFailed,new InvalidOperationException("password=SECRET_VALUE&user_account=PRIVATE_ID",new Exception("INNER_SECRET")));
                log.Result(LoginState.TemporaryFailure);
                string text=File.ReadAllText(Path.Combine(dir,"startup.log"));
                Check.True(text.Contains("ProcessStarted")); Check.True(text.Contains("AuthenticationFailed"));
                Check.True(text.Contains("InvalidOperationException")); Check.True(text.Contains("TemporaryFailure"));
                Check.True(!text.Contains("SECRET")&&!text.Contains("PRIVATE_ID")&&!text.Contains("password="));
            });
        }
        [Test("diagnostics")] public static void ManualLaunchPreservesStartupEvidence() {
            InDirectory(dir=>{
                new ActivityLog(dir,true).Write(ActivityEvent.ProcessStarted);
                string path=Path.Combine(dir,"startup.log"), before=File.ReadAllText(path);
                new ActivityLog(dir,false).Write(ActivityEvent.WindowRevealed);
                Check.Equal(before,File.ReadAllText(path));
                Check.True(File.ReadAllText(Path.Combine(dir,"manual.log")).Contains("WindowRevealed"));
            });
        }
        [Test("diagnostics")] public static void RepeatedRunsKeepBoundedHistoryAndNewestEntry() {
            InDirectory(dir=>{
                var log=new ActivityLog(dir,true);
                for(int i=0;i<3000;i++)log.Write(ActivityEvent.WaitingForNetwork);
                log.Write(ActivityEvent.ProcessExited);
                Check.True(File.ReadAllText(Path.Combine(dir,"startup.log")).Contains("ProcessExited"));
                Check.Equal(2,Directory.GetFiles(dir).Length);
                foreach(string path in Directory.GetFiles(dir))Check.True(new FileInfo(path).Length<=66000);
            });
        }
        [Test("diagnostics")] public static void UnwritableLogDoesNotThrow() {
            InDirectory(dir=>{
                string blocker=Path.Combine(dir,"file");File.WriteAllText(blocker,"block");
                var log=new ActivityLog(blocker,true);
                log.Write(ActivityEvent.ProcessStarted);log.Result(LoginState.Online);log.Failure(ActivityEvent.FatalException,new IOException("secret"));
                Check.Equal("block",File.ReadAllText(blocker));
            });
        }
    }
}
