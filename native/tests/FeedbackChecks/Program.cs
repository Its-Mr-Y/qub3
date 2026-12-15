using System;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Qub3.Native;

class Program
{
    static void Check(bool ok, string what) { if (!ok) throw new Exception("Feedback check: " + what); }
    static HttpResponseMessage Reply(int code, string json) =>
        new HttpResponseMessage((HttpStatusCode)code) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    sealed class Handler : HttpMessageHandler
    {
        public Func<HttpRequestMessage, Task<HttpResponseMessage>> Respond;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => Respond(request);
    }
    static async Task Main()
    {
        var navDraft = new NativeFeedbackDraft();
        var nav = new NativeFeedbackNavigation();
        Check(nav.Step(navDraft, false, true, false, false, true, false) == NativeFeedbackAction.None,
            "closed feedback ignores controller");
        navDraft.Show();
        Check(nav.Step(navDraft, false, true, false, false, false, false) == NativeFeedbackAction.None
            && nav.Selected == NativeFeedbackNavigation.CategoryRow, "D-pad opens category row");
        nav.Step(navDraft, false, false, false, true, false, false);
        Check(navDraft.Category == "Bug report", "D-pad changes only allowlisted category");
        nav.Step(navDraft, false, true, false, false, false, false);
        Check(nav.Selected == NativeFeedbackNavigation.SendRow &&
            nav.Step(navDraft, false, false, false, false, true, false) == NativeFeedbackAction.Send,
            "pad selects send without inventing response");
        Check(navDraft.Text == "" && navDraft.Message == "", "pad action does not fabricate sent status");
        Check(nav.Step(navDraft, false, false, false, false, false, true) == NativeFeedbackAction.Close,
            "pad cancel closes independently from pending send");
        navDraft.Close();
        nav.Reset();
        Check(nav.Selected == NativeFeedbackNavigation.CloseRow, "new form resets pad focus");

        var form = new NativeFeedbackDraft();
        int calls = 0;
        form.SetText("not open");
        await form.Submit((id, cat, text) => { calls++; return Task.FromResult("sent"); }, () => true);
        Check(calls == 0, "closed form must not send");
        form.Show(); form.SetText(" ab ");
        await form.Submit((id, cat, text) => { calls++; return Task.FromResult("sent"); }, () => true);
        Check(calls == 0 && form.Text == " ab ", "minimum length");
        form.SetText(new string('x', 4100));
        Check(form.Text.Length == 4000, "length bound");
        form.SetText("  <bug>&\nhello  "); form.SetCategory("Bug report");
        form.SetCategory("unexpected"); Check(form.Category == "Bug report", "category allowlist");
        var handler = new Handler();
        string firstId = null;
        int requests = 0;
        handler.Respond = async request => {
            requests++;
            Check(request.Method == HttpMethod.Post && request.RequestUri.AbsoluteUri == "http://127.0.0.1:34567/api/suggestions", "endpoint");
            Check(request.Content.Headers.ContentType.MediaType == "application/json", "JSON content type");
            var payload = JObject.Parse(await request.Content.ReadAsStringAsync());
            Check(payload.Count == 3 && (string)payload["text"] == "<bug>&\nhello" &&
                (string)payload["category"] == "Bug report", "escaped exact body");
            var id = (string)payload["id"];
            Check(NativeFeedbackDraft.ValidId(id), "random 128-bit id format");
            if (firstId == null) firstId = id;
            else Check(id == firstId, "retry retained original id");
            if (requests == 1) return Reply(429, "{\"error\":\"Please wait a minute between suggestions. Limit: five per hour.\"}");
            if (requests == 2) return Reply(202, "{\"ok\":true,\"id\":\"" + id + "\",\"status\":\"invented\"}");
            return Reply(202, "{\"ok\":true,\"id\":\"" + id + "\",\"status\":\"queued\"}");
        };
        using (var http = new HttpClient(handler))
        {
            var api = new NativeFeedbackApi(http, new Uri("http://127.0.0.1:34567/"), CancellationToken.None);
            await form.Submit(api.Send, () => true);
            Check(form.Text.Length > 0 && form.Message.Contains("Please wait"), "server rejection retains draft");
            await form.Submit(api.Send, () => true);
            Check(form.Text.Length > 0 && form.Message.Contains("Invalid feedback receipt"), "unrecognized success rejected");
            await form.Submit(api.Send, () => true);
            Check(form.Text == "" && form.Message.Contains("queued"), "only exact accepted receipt clears draft");
            form.SetText("new draft");
            Check(form.Text == "new draft", "draft editable after receipt");
            handler.Respond = request => Task.FromResult(Reply(202, "{\"ok\":true,\"id\":\"00000000000000000000000000000000\",\"status\":\"sent\"}"));
            await form.Submit(api.Send, () => true);
            Check(form.Text == "new draft" && form.Message.Contains("Invalid feedback receipt"), "receipt id must match");
            handler.Respond = request => Task.FromResult(Reply(409, "{\"error\":\"This reference was already used.\"}"));
            await form.Submit(api.Send, () => true);
            Check(form.Text == "new draft" && form.Message.Contains("reference was already used"), "conflicting id is not a receipt");
            handler.Respond = request => Task.FromResult(Reply(500, "{\"error\":\"<user data> injected error\"}"));
            await form.Submit(api.Send, () => true);
            Check(form.Text == "new draft" && !form.Message.Contains("<user data>"), "arbitrary remote error cannot reach GUI");
            handler.Respond = async request => {
                var payload = JObject.Parse(await request.Content.ReadAsStringAsync());
                return Reply(200, "{\"ok\":true,\"id\":\"" + (string)payload["id"] + "\",\"status\":\"sent\"}");
            };
            await form.Submit(api.Send, () => true);
            Check(form.Text == "" && form.Message.Contains("accepted by the mail server"),
                "only matching sent receipt has sent copy");
            form.SetText("next draft");
            handler.Respond = request => Task.FromResult(Reply(401, "{\"error\":\"Sign in before sending a suggestion.\"}"));
            await form.Submit(api.Send, () => true);
            Check(form.Message.Contains("Sign in") && form.Text == "next draft", "account required");
            handler.Respond = request => Task.FromResult(Reply(403, "{\"error\":\"Send suggestions from the game.\"}"));
            await form.Submit(api.Send, () => true);
            Check(form.Message.Contains("from the game"), "origin guard not bypassed");
            handler.Respond = request => Task.FromResult(Reply(200, "{\"error\":\"fake\",\"ok\":true}"));
            await form.Submit(api.Send, () => true);
            Check(form.Text == "next draft", "missing status not sent");
        }
        var held = new TaskCompletionSource<string>();
        form.SetText("hold draft");
        var inFlight = form.Submit((id, cat, text) => held.Task, () => true);
        Check(form.Sending, "in-flight state");
        form.SetText("ignored"); Check(form.Text == "hold draft", "freeze edits in flight");
        form.Close(); form.Show(); form.SetText("replaced draft");
        held.SetResult("sent"); await inFlight;
        Check(form.Text == "replaced draft" && !form.Sending && form.Message == "", "closed completion cannot consume new draft");
        var heldGeneration = new TaskCompletionSource<string>();
        bool active = true;
        var stale = form.Submit((id, cat, text) => heldGeneration.Task, () => active);
        active = false; form.Invalidate(); heldGeneration.SetResult("sent"); await stale;
        Check(form.Text == "replaced draft", "stale generation cannot accept");
        // If the session switches while a request completes, even an accepted-looking
        // old receipt must not clear the draft or leave the UI claiming it is sending.
        bool generationCurrent = true;
        var delayed = new TaskCompletionSource<string>();
        var staleWithoutClose = form.Submit((id, cat, text) => delayed.Task, () => generationCurrent);
        Check(form.Sending, "old session request in flight");
        generationCurrent = false;
        delayed.SetResult("sent"); await staleWithoutClose;
        Check(!form.Sending && form.Text == "replaced draft" &&
            form.Message.Contains("Session changed") && !form.Message.Contains("Sending"),
            "generation switch preserves draft without hanging sending label");
        await form.Submit((id, cat, text) => Task.FromResult("sent"), () => false);
        Check(form.Text == "replaced draft", "not signed in cannot send");
        form.SetCategory("Balance");
        form.SetText("old account private draft");
        var forgetReceipt = new TaskCompletionSource<string>();
        string oldId = null;
        var forgetInFlight = form.Submit((id, cat, text) => {
            oldId = id; return forgetReceipt.Task;
        }, () => true);
        Check(form.Sending && NativeFeedbackDraft.ValidId(oldId), "sign-out pending reference");
        form.Forget();
        forgetReceipt.SetResult("sent"); await forgetInFlight;
        Check(!form.Open && !form.Sending && form.Text == "" && form.Message == "" &&
            form.Category == "Suggestion", "browser-style sign-out forgets prior account draft");
        form.Show(); form.SetText("new account draft");
        string newId = null;
        await form.Submit((id, cat, text) => {
            newId = id; return Task.FromResult("queued");
        }, () => true);
        Check(newId != oldId && form.Text == "" && form.Message.Contains("queued"),
            "new account cannot inherit old idempotency key");
        try { new NativeFeedbackApi(new HttpClient(handler), new Uri("https://example.com/"), CancellationToken.None); throw new Exception("remote endpoint admitted"); }
        catch (ArgumentException) { }
        Console.WriteLine("FeedbackChecks: installed Core request/rejection/lifecycle/escaping/bounds PASS");
    }
}
