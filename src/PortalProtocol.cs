using System;
using System.Net;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
namespace CampusLogin {
    public static class PortalProtocol {
        public static string Encode(string value) { return Uri.EscapeDataString(value); }
        public static Uri CreateRequest(CampusProfile profile,LoginSettings settings,IPAddress ip,string callback) {
            AccountRules.Validate(settings);
            if(ip==null||ip.AddressFamily!=System.Net.Sockets.AddressFamily.InterNetwork||ip.Equals(IPAddress.Any)) throw new ArgumentException("未找到校园网 IPv4 地址。");
            if(!Regex.IsMatch(callback??"",@"^[A-Za-z_][A-Za-z0-9_]{0,63}$")) throw new ArgumentException("无效的回调参数。");
            var fields=new Dictionary<string,string> {
                {"c","Portal"},{"a","login"},{"callback",callback},{"login_method","1"},
                {"user_account",AccountRules.Build(settings.StudentId,settings.Carrier)},{"user_password",settings.Password},
                {"wlan_user_ip",ip.ToString()},{"wlan_user_mac","000000000000"},{"wlan_ac_ip",profile.AcIp},
                {"wlan_ac_name",profile.AcName},{"jsVersion","3.0"},{"_",DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture)}
            };
            var parts=new List<string>(); foreach(var field in fields) parts.Add(field.Key+"="+Encode(field.Value));
            var uri=new UriBuilder(profile.Endpoint); uri.Query=string.Join("&",parts); return uri.Uri;
        }
        public static LoginResult Parse(string body,string callback) {
            var unknown=LoginResult.Of(LoginState.UnknownResponse,"无法识别认证服务器响应，请稍后重试或打开学校认证页面。");
            if(string.IsNullOrWhiteSpace(body)||body.Length>65536) return unknown;
            string json=body.Trim();
            if(!json.StartsWith("{",StringComparison.Ordinal)) {
                var match=Regex.Match(json,@"^"+Regex.Escape(callback??"")+@"\s*\(([\s\S]*)\)\s*;?\s*$");
                if(!match.Success) return unknown; json=match.Groups[1].Value;
            }
            try {
                var obj=new JavaScriptSerializer{MaxJsonLength=65536,RecursionLimit=16}.DeserializeObject(json) as Dictionary<string,object>;
                object result; if(obj==null||!obj.TryGetValue("result",out result)||result is bool||result==null) return unknown;
                string value=Convert.ToString(result,CultureInfo.InvariantCulture);
                if(value=="1") return LoginResult.Of(LoginState.AuthenticatedUnverified,"认证成功，外网连接尚未确认。");
                if(value!="0") return unknown;
                object msg; obj.TryGetValue("msg",out msg); string message=(msg as string??"").ToLowerInvariant();
                if(message.Contains("密码错误")||message.Contains("账号或密码")||message.Contains("用户名或密码")||message.Contains("password error")||message.Contains("password incorrect")||message.Contains("invalid password"))
                    return LoginResult.Of(LoginState.InvalidCredentials,"账号或密码错误，请检查学号、密码和运营商。");
                return LoginResult.Of(LoginState.Rejected,"认证被拒绝，请检查账号、运营商或在学校认证页面查看原因。");
            } catch(ArgumentException) { return unknown; } catch(InvalidOperationException) { return unknown; }
        }
    }
}
