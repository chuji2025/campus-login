using System; using System.Diagnostics; using System.IO; using System.Threading;
using System.Text; using System.Runtime.InteropServices;
namespace CampusLogin.Tests {
    public static class ProcessSmokeTests {
        [Test("process")] public static void DuplicateAutomaticLaunchDoesNotRevealExistingInstance(){
            using(var primary=new SingleInstance()) {
                Check.True(primary.IsPrimary);
                string exe=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"CampusLogin.exe");
                using(var second=Process.Start(new ProcessStartInfo(exe,"--startup"){UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden})) {
                    try {Check.True(second.WaitForExit(4000));Check.Equal(0,second.ExitCode);Check.True(!primary.Activation.WaitOne(0));}
                    finally {if(!second.HasExited){second.Kill();second.WaitForExit(2000);}}
                }
            }
        }
        private delegate bool WindowCallback(IntPtr handle,IntPtr state);
        [DllImport("user32.dll")] private static extern bool EnumWindows(WindowCallback callback,IntPtr state);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr handle,out uint id);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr handle);
        [DllImport("user32.dll",CharSet=CharSet.Unicode)] private static extern int GetWindowText(IntPtr handle,StringBuilder text,int count);
        [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr handle,uint message,IntPtr wparam,IntPtr lparam);
        private static IntPtr MainWindow(int pid){IntPtr found=IntPtr.Zero;EnumWindows((handle,state)=>{uint owner;GetWindowThreadProcessId(handle,out owner);if(owner==pid&&IsWindowVisible(handle)){var text=new StringBuilder(128);GetWindowText(handle,text,128);if(text.ToString()=="校园网登录 · CampusLogin")found=handle;}return true;},IntPtr.Zero);return found;}
        [Test("process")] public static void SecondExecutableActivationExits(){
            string exe=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"CampusLogin.exe");
            if(!File.Exists(exe))throw new Exception("Build Release before process smoke tests.");
            using(var first=Process.Start(new ProcessStartInfo(exe){UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden})) {
                try {Thread.Sleep(1000);Check.True(!first.HasExited);
                    using(var second=Process.Start(new ProcessStartInfo(exe){UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden})) {
                        try {Check.True(second.WaitForExit(4000));Check.Equal(0,second.ExitCode);}finally{if(!second.HasExited){second.Kill();second.WaitForExit(2000);}}
                    }
                    var watch=Stopwatch.StartNew();IntPtr window=IntPtr.Zero;while(watch.ElapsedMilliseconds<2000){window=MainWindow(first.Id);if(window!=IntPtr.Zero)break;Thread.Sleep(20);}
                    Check.True(window!=IntPtr.Zero);Check.True(PostMessage(window,0x0010,IntPtr.Zero,IntPtr.Zero));Check.True(first.WaitForExit(2000));
                }finally{if(!first.HasExited){first.Kill();first.WaitForExit(2000);}}
            }
        }
    }
}
