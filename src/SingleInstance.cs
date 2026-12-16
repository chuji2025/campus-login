using System;
using System.Security.Principal;
using System.Threading;
namespace CampusLogin {
    internal sealed class SingleInstance:IDisposable {
        private readonly Mutex mutex;
        public readonly bool IsPrimary;
        public readonly EventWaitHandle Activation;
        public SingleInstance() {
            string identity;using(var user=WindowsIdentity.GetCurrent())identity=user.User.Value;
            string name=@"Local\CampusLogin."+identity;
            bool created;mutex=new Mutex(true,name+".Mutex",out created);IsPrimary=created;
            try {Activation=new EventWaitHandle(false,EventResetMode.AutoReset,name+".Activate");}
            catch {if(IsPrimary)mutex.ReleaseMutex();mutex.Dispose();throw;}
        }
        public void Signal(){Activation.Set();}
        public void Dispose(){Activation.Dispose();if(IsPrimary)mutex.ReleaseMutex();mutex.Dispose();}
    }
}
