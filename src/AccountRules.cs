using System;
namespace CampusLogin {
    public static class AccountRules {
        private static readonly string[] Suffixes = { "@keda", "@cmcc", "@unicom", "@telecom" };
        public static string Normalize(string input,ref Carrier carrier) {
            string id=(input??"").Trim();
            for(int i=0;i<Suffixes.Length;i++) if(id.EndsWith(Suffixes[i],StringComparison.OrdinalIgnoreCase)) { id=id.Substring(0,id.Length-Suffixes[i].Length); carrier=(Carrier)i; break; }
            if(id.Length==0 || id.Length>128 || id.IndexOf('@')>=0) throw new ArgumentException("请填写有效学号；运营商请从下拉框选择。");
            foreach(char ch in id) if(char.IsWhiteSpace(ch)||char.IsControl(ch)) throw new ArgumentException("学号不能包含空格或换行。");
            return id;
        }
        public static string Build(string studentId,Carrier carrier) {
            if(!Enum.IsDefined(typeof(Carrier),carrier)) throw new ArgumentException("请选择运营商。");
            string id=Normalize(studentId,ref carrier); return id+Suffixes[(int)carrier];
        }
        public static void Validate(LoginSettings settings) {
            if(settings==null) throw new ArgumentException("请填写登录信息。");
            Build(settings.StudentId,settings.Carrier);
            if(!Enum.IsDefined(typeof(StartupWindowMode),settings.WindowMode))throw new ArgumentException("请选择开机时的窗口显示方式。");
            if(settings.StartupHotspotDelaySeconds<0||settings.StartupHotspotDelaySeconds>120)throw new ArgumentException("热点启动延迟需要在 0 到 120 秒之间。");
            if(string.IsNullOrEmpty(settings.Password)||settings.Password.Length>1024) throw new ArgumentException("请填写密码（不超过 1024 个字符）。");
        }
    }
}
