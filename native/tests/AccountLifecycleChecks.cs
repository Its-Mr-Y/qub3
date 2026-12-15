// Offline synthetic responses through the installed AccountApi and actual NativeAccountUI.
// No real HTTP calls, account fixtures, browser, Unity player or secret output.
using System;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Qub3.Native;
using Qub3.UnityClient;
using Newtonsoft.Json.Linq;

internal sealed class LocalReplies : HttpMessageHandler
{
    public HttpStatusCode Status;
    public string Body;
    public string Path;
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
    {
        Path = request.RequestUri.AbsolutePath;
        return Task.FromResult(new HttpResponseMessage(Status)
        {
            Content = new StringContent(Body, Encoding.UTF8, "application/json")
        });
    }
}
internal static class AccountLifecycleChecks
{
    static void Require(bool value, string caseName)
    {
        if (!value) throw new Exception("FAIL " + caseName);
    }
    static async Task<AccountException> Reject(Task<AccountResult> task)
    {
        try { await task; }
        catch (AccountException e) { return e; }
        throw new Exception("Expected refusal");
    }
    static async Task Main()
    {
        using (var handler = new LocalReplies())
        using (var client = new HttpClient(handler))
        {
            var api = new AccountApi(client, new Uri("http://127.0.0.1:1/"), CancellationToken.None);
            var ui = new NativeAccountUI { Current = NativeAccountUI.Form.Password, Password = "synthetic", OldPassword = "synthetic" };
            handler.Status = HttpStatusCode.Unauthorized;
            handler.Body = "{\"error\":\"Sign in first.\"}";
            var expiredOrSignedOut = await Reject(api.ChangePassword("synthetic", "synthetic"));
            Require(handler.Path == "/api/account/password" && expiredOrSignedOut.Problem == AccountProblem.SignInRequired, "password auth guard");
            ui.Present(expiredOrSignedOut);
            Require(ui.Current == NativeAccountUI.Form.SignIn && ui.Password == "" && ui.OldPassword == "" && ui.Field == "", "sign-in recovery clears secrets");
            handler.Status = HttpStatusCode.OK;
            handler.Body = "{\"account\":null}";
            Require((await api.Me()).User == null, "anonymous me has no expiry claim");
            handler.Status = HttpStatusCode.Forbidden;
            handler.Body = "{\"error\":\"Testing access for this account has ended. Ask Yanni.\"}";
            var ended = await Reject(api.Login("tester", "synthetic"));
            Require(handler.Path == "/api/account/login" && ended.Problem == AccountProblem.TestingEnded, "tester access only on login 403");
            ui.Present(ended);
            Require(ui.Message.Contains("Ask Yanni") && !ui.Message.Contains("synthetic"), "testing help");
            handler.Body = "{\"error\":\"This account is switched off. Ask Yanni.\"}";
            Require((await Reject(api.Login("tester", "synthetic"))).Problem == AccountProblem.None, "disabled wrong status");
            handler.Status = HttpStatusCode.Unauthorized;
            var disabled = await Reject(api.Login("tester", "synthetic"));
            Require(disabled.Problem == AccountProblem.AccountDisabled, "disabled exact login");
            ui.Present(disabled);
            Require(ui.Message.Contains("Ask Yanni"), "disabled help");
            handler.Body = "{\"error\":\"Wrong username or password.\"}";
            Require((await Reject(api.Login("tester", "synthetic"))).Problem == AccountProblem.None, "wrong password is not disabled");
            handler.Body = "{\"error\":\"Sign in first.\"}";
            Require((await Reject(api.Login("tester", "synthetic"))).Problem == AccountProblem.None, "operation not password");
            handler.Status = HttpStatusCode.BadRequest;
            handler.Body = "{\"error\":\"Usernames are 3 to 20 characters.\",\"field\":\"user\"}";
            var form = new NativeAccountUI { Current = NativeAccountUI.Form.Signup };
            form.Present(await Reject(api.Signup("x", "synthetic", "Name", "synthetic")));
            Require(form.Message == "Usernames are 3 to 20 characters." && form.Field == "user", "server validation wording shown");
            handler.Status = HttpStatusCode.ServiceUnavailable;
            form.Present(await Reject(api.Signup("x", "synthetic", "Name", "synthetic")));
            Require(form.Message.StartsWith("Account request could not be completed") && form.Field == "", "outage stays generic");
            handler.Status = HttpStatusCode.ServiceUnavailable;
            handler.Body = "{\"error\":\"Testing access for this account has ended. Ask Yanni.\"}";
            Require((await Reject(api.Login("tester", "synthetic"))).Problem == AccountProblem.None, "outage is not access loss");
            handler.Status = HttpStatusCode.Unauthorized;
            handler.Body = "{\"error\":\"Sign in first.\",\"field\":\"old\"}";
            Require((await Reject(api.ChangePassword("synthetic", "synthetic"))).Problem == AccountProblem.None, "field is not auth loss");
            handler.Body = "{\"error\":\"Sign in first.\",\"field\":\"unknown\"}";
            // An unexpected field must not upgrade an ambiguous refusal to a typed claim.
            Require((await Reject(api.ChangePassword("synthetic", "synthetic"))).Problem == AccountProblem.None, "unknown field is not auth loss");
            handler.Body = "{\"error\":\"Sign in first.\"}";
            handler.Status = HttpStatusCode.OK;
            Require((await Reject(api.ChangePassword("synthetic", "synthetic"))).Problem == AccountProblem.None, "stale HTTP 200 error is malformed");
            handler.Body = "{\"ok\":true}";
            await api.Logout();
            Require(handler.Path == "/api/account/logout", "logout response path");
            handler.Status = HttpStatusCode.Unauthorized;
            handler.Body = "<html>Sign in first.</html>";
            var malformed = await Reject(api.ChangePassword("synthetic", "synthetic"));
            Require(malformed.Problem == AccountProblem.None && malformed.Message == "Invalid account response.", "html not session proof");
            handler.Body = "{\"error\":\"Sign in first.\\u0000\"}";
            Require((await Reject(api.ChangePassword("synthetic", "synthetic"))).Problem == AccountProblem.None, "encoded non-exact response");
            handler.Body = "{\"error\":\"Testing access for this account has ended. Ask Yanni.\",\"field\":\"pass\"}";
            handler.Status = HttpStatusCode.Forbidden;
            Require((await Reject(api.Login("tester", "synthetic"))).Problem == AccountProblem.None, "field tainted tester status");
            Require(AccountServerRefusal.FromAcceptedFrame(JObject.Parse("{\"t\":\"closed\",\"kind\":\"signin\"}")) == AccountServerProblem.None, "close not forced signout");
            Require(AccountServerRefusal.FromAcceptedFrame(JObject.Parse("{\"t\":\"refused\",\"kind\":\"signin\",\"ban\":{}}")) == AccountServerProblem.None, "conflicting refusal");
            Require(AccountServerRefusal.FromAcceptedFrame(JObject.Parse("{\"t\":\"refused\",\"ban\":{\"reason\":[],\"until\":0}}")) == AccountServerProblem.None, "malformed ban");
            ui.PresentServerRefusal(AccountServerProblem.None);
            Require(ui.Message.Contains("Ask Yanni"), "untyped socket event does not change form");
            var signOut = AccountServerRefusal.FromAcceptedFrame(JObject.Parse("{\"t\":\"refused\",\"kind\":\"signin\",\"ban\":null}"));
            Require(signOut == AccountServerProblem.SignInRequired, "original forced signout envelope");
            ui.PresentServerRefusal(signOut);
            Require(ui.Current == NativeAccountUI.Form.SignIn && ui.Message.Contains("Sign in again"), "explicit signout guidance");
            var ban = AccountServerRefusal.FromAcceptedFrame(JObject.Parse("{\"t\":\"refused\",\"msg\":\"This pilot is banned: private\",\"ban\":{\"reason\":\"private\",\"until\":0}}"));
            Require(ban == AccountServerProblem.PilotBanned, "original ban envelope");
            ui.PresentServerRefusal(ban);
            Require(ui.Message.Contains("pilot is banned") && !ui.Message.Contains("reason"), "typed ban guidance without server detail");
            ui.Password = "synthetic";
            ui.BeginNaming();
            Require(ui.Current == NativeAccountUI.Form.Naming && ui.Password == "", "naming transition clears secret");
            UnityEngine.GUILayout.Click = true;
            NativeAccountUI.Form submitted = NativeAccountUI.Form.SignIn;
            ui.Draw(false, form => submitted = form);
            Require(submitted == NativeAccountUI.Form.Naming && UnityEngine.GUILayout.LastButton == "CHOOSE PILOT NAME", "actual naming form submit");
            string named;
            const string acct = "\"acct\":{\"user\":\"tester\",\"named\":true}";
            const string prof = "\"prof\":{\"named\":true,\"callsign\":\"New Pilot\"}";
            var namedFrame = JObject.Parse("{\"t\":\"pname\",\"ok\":true," + acct + "," + prof + "}");
            Require(AccountNaming.FromAcceptedFrame(namedFrame, "tester", " New Pilot! ", out named) == AccountNameOutcome.Named && named == "New Pilot", "authoritative canonical name");
            ui.PresentNameOutcome(AccountNameOutcome.Named);
            Require(ui.Message == "Saved.", "receipt-driven name presentation");
            Require(AccountNaming.FromAcceptedFrame(namedFrame, "other", "New Pilot", out named) == AccountNameOutcome.None, "cross-account stale receipt");
            Require(AccountNaming.FromAcceptedFrame(namedFrame, "tester", "Other Pilot", out named) == AccountNameOutcome.None, "stale intent receipt");
            Require(AccountNaming.FromAcceptedFrame(JObject.Parse("{\"t\":\"prof\",\"ok\":true," + acct + "," + prof + "}"), "tester", "New Pilot", out named) == AccountNameOutcome.None, "generic profile is not name receipt");
            Require(AccountNaming.FromAcceptedFrame(JObject.Parse("{\"t\":\"pname\",\"ok\":true,\"acct\":{\"user\":\"tester\",\"named\":false}," + prof + "}"), "tester", "New Pilot", out named) == AccountNameOutcome.None, "malformed success blocked");
            Require(AccountNaming.FromAcceptedFrame(JObject.Parse("{\"t\":\"pname\",\"ok\":false,\"err\":\"The pilot name is taken.\",\"acct\":{\"user\":\"tester\",\"named\":false},\"prof\":{\"named\":false,\"callsign\":\"Pilot\"}}"), "tester", "New Pilot", out named) == AccountNameOutcome.Refused, "server name collision");
            ui.PresentNameOutcome(AccountNameOutcome.Refused);
            Require(ui.Field == "name" && ui.Message == "Try another name.", "safe collision UI without remote text");
            // HELP returns before the normal form footer. An accepted explicit sign-in
            // refusal or recovery notice must remain visible while HELP is selected.
            ui.Switch(NativeAccountUI.Form.Recovery);
            ui.Message = "synthetic guidance shown on HELP";
            UnityEngine.GUILayout.Labels.Clear();
            ui.Draw(false, _ => throw new Exception("HELP cannot submit credentials"));
            Require(UnityEngine.GUILayout.Labels.Contains("synthetic guidance shown on HELP"), "recovery guidance must be drawn");
            ui.PresentServerRefusal(AccountServerProblem.PilotBanned);
            UnityEngine.GUILayout.Labels.Clear();
            ui.Draw(false, _ => throw new Exception("HELP cannot submit credentials"));
            Require(UnityEngine.GUILayout.Labels.Contains(ui.Message) && ui.Message.Contains("banned"), "accepted ban guidance visible in HELP without raw reason");
            Console.WriteLine("PASS installed account response categories, malformed/stale guards, UI lifecycle, naming and help guidance");
        }
    }
}
