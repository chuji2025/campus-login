using System;
using System.Linq;
using System.IO;
using System.Windows.Forms;
using System.Threading;
namespace CampusLogin {
    internal static class Program {
        [STAThread] public static void Main(string[] args) {
            if(PowerEthernetCheckCli.TryRun(args))return;
            if(PortalGuardCli.TryRun(args))return;
            ActivityLog log=ActivityLog.Disabled;
            bool startup=args.Contains("--startup");MainForm activeForm=null;
            try {
                log=new ActivityLog(Path.Combine(ConfigurationStore.DefaultDirectory,"logs"),startup);
                log.Write(ActivityEvent.ProcessStarted);
                AppDomain.CurrentDomain.UnhandledException+=(s,e)=>log.Failure(ActivityEvent.FatalException,e.ExceptionObject as Exception);
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException+=(s,e)=>{
                    log.Failure(ActivityEvent.UiUnhandledException,e.Exception);
                    if(startup&&(activeForm==null||activeForm.SuppressStartupDialogs)) {
                        if(activeForm!=null&&!activeForm.IsDisposed)activeForm.Close();else Application.Exit();
                    } else MessageBox.Show("操作遇到问题，请重新打开软件。","校园网登录 · CampusLogin",MessageBoxButtons.OK,MessageBoxIcon.Information);
                };
                using(var instance=new SingleInstance()) {
                    if(!instance.IsPrimary){if(!startup){instance.Signal();log.Write(ActivityEvent.ExistingInstanceSignalled);}else log.Write(ActivityEvent.DuplicateStartupIgnored);return;}
                    log.Write(ActivityEvent.PrimaryInstance);
                    var profile=CampusProfile.Default;
                    using(var form=new MainForm(new ConfigurationStore(ConfigurationStore.DefaultDirectory),new StartupRegistration(new RegistryStartupValueStore()),new LoginCoordinator(profile,new NetworkEnvironment(profile),new NetworkTransport(),new NetworkTransport.RealWaiter(),new HotspotService(new PowerShellHotspotRunner(),log),log),startup,log,new WindowsConnectionStateSource())) {
                        activeForm=form;
                        IntPtr window=form.Handle;
                        var registration=ThreadPool.RegisterWaitForSingleObject(instance.Activation,(s,t)=>{
                            try {if(!form.IsDisposed)form.BeginInvoke(new Action(form.Reveal));}catch(InvalidOperationException){}
                        },null,Timeout.Infinite,false);
                        try {log.Write(ActivityEvent.MessageLoopStarted);Application.Run(form);} finally {registration.Unregister(null);}
                    }
                }
            } catch(Exception ex) {log.Failure(ActivityEvent.FatalException,ex);if(!startup||(activeForm!=null&&!activeForm.SuppressStartupDialogs))MessageBox.Show("软件未能启动，请检查 Windows 运行环境，或关闭已有实例后重试。","校园网登录 · CampusLogin",MessageBoxButtons.OK,MessageBoxIcon.Information);}
            finally {log.Write(ActivityEvent.ProcessExited);}
        }
    }
}
