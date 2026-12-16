using System;
using System.Net;
namespace CampusLogin.Tests {
    public static class ProtocolTests {
        [Test("protocol")] public static void MapsAllFourCarriers() {
            Check.Equal("20260001@keda", AccountRules.Build("20260001",Carrier.Campus));
            Check.Equal("20260001@cmcc", AccountRules.Build("20260001",Carrier.Mobile));
            Check.Equal("20260001@unicom", AccountRules.Build("20260001",Carrier.Unicom));
            Check.Equal("20260001@telecom", AccountRules.Build("20260001",Carrier.Telecom));
        }
        [Test("protocol")] public static void NormalizeRecognizedSuffix() { var c=Carrier.Mobile; Check.Equal("20260001",AccountRules.Normalize(" 20260001@unicom ",ref c)); Check.Equal(Carrier.Unicom,c); }
        [Test("protocol")] public static void RejectsUnknownSuffixAndEmptyId() { var c=Carrier.Campus; Check.Throws<ArgumentException>(()=>AccountRules.Normalize("abc@bad",ref c)); Check.Throws<ArgumentException>(()=>AccountRules.Build(" ",c)); }
        [Test("protocol")] public static void RejectsDoubleSuffixAndUndefinedCarrier() { Check.Throws<ArgumentException>(()=>AccountRules.Build("abc@unicom@unicom",Carrier.Unicom)); Check.Throws<ArgumentException>(()=>AccountRules.Build("abc",(Carrier)9)); }
        [Test("protocol")] public static void RequestEncodesPasswordWithoutTrimming() {
            var s=new LoginSettings{StudentId="20260001",Password=" a&+%#?中文 ",Carrier=Carrier.Unicom};
            var u=PortalProtocol.CreateRequest(CampusProfile.Default,s,IPAddress.Parse("10.160.2.4"),"cb123");
            Check.True(u.Query.Contains("user_password=%20a%26%2B%25%23%3F%E4%B8%AD%E6%96%87%20"));
            Check.True(u.Query.Contains("user_account=20260001%40unicom"));
            Check.True(u.Query.Contains("wlan_user_ip=10.160.2.4"));
            Check.Equal("",u.Fragment);
        }
        [Test("protocol")] public static void JsonpReportsAuthenticatedNotOnline() { Check.Equal(LoginState.AuthenticatedUnverified,PortalProtocol.Parse("cb({\"result\":1});","cb").State); }
        [Test("protocol")] public static void PlainJsonAccepted() { Check.Equal(LoginState.AuthenticatedUnverified,PortalProtocol.Parse("{\"result\":\"1\"}","cb").State); }
        [Test("protocol")] public static void UnknownResponseDoesNotBecomeSuccess() {
            foreach(var s in new[]{"<html>login</html>","wrong({\"result\":1})","", "{\"result\":true}","{\"result\":\"yes\"}","[]"}) Check.Equal(LoginState.UnknownResponse,PortalProtocol.Parse(s,"cb").State);
        }
        [Test("protocol")] public static void CredentialErrorClassifiedWithoutLeakingResponse() { var r=PortalProtocol.Parse("{\"result\":0,\"msg\":\"password error secret123\"}","cb"); Check.Equal(LoginState.InvalidCredentials,r.State); Check.True(!r.Message.Contains("secret123")); }
        [Test("protocol")] public static void UnknownRejectionNotGuessedAsPasswordError() { Check.Equal(LoginState.Rejected,PortalProtocol.Parse("{\"result\":0,\"msg\":\"E2531\"}","cb").State); }
        [Test("protocol")] public static void OversizedResponseRejected() { Check.Equal(LoginState.UnknownResponse,PortalProtocol.Parse(new string('a',65537),"cb").State); }
        [Test("protocol")] public static void PlaceholderIpAndUnsafeCallbackRejected() { var s=new LoginSettings{StudentId="a",Password="p",Carrier=Carrier.Campus}; Check.Throws<ArgumentException>(()=>PortalProtocol.CreateRequest(CampusProfile.Default,s,IPAddress.Any,"cb")); Check.Throws<ArgumentException>(()=>PortalProtocol.CreateRequest(CampusProfile.Default,s,IPAddress.Parse("10.160.1.1"),"cb);evil(")); }
    }
}
